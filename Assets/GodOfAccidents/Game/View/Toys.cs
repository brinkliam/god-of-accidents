using System.Collections.Generic;
using GOA.Sim;
using UnityEngine;

namespace GOA.Game
{
    /// <summary>One of several things that lie about whole after something else has brought them down.</summary>
    public struct Fallen { public int piece; public Vector3 at; public Quaternion turn; public float spin; }

    /// <summary>
    /// One of the things around the village that only needs the smallest push: how it stands, how it gives way, and how it
    /// looks while it waits to be put right. What it does to people is the simulation's business (World.Pranks.cs).
    /// </summary>
    sealed class ToyView
    {
        readonly PropType _type;
        readonly GameObject _go;
        readonly Transform _root;
        Transform _part;                 // the piece that moves: bell, hive, sign, gate
        Vector3 _partAt;
        readonly List<Transform> _cloths = new List<Transform>();
        readonly List<Vector3> _clothAt = new List<Vector3>();
        int _state = -1;
        float _since = 99;
        bool _bonked;
        int _burst;                      // which melons have burst already
        int _gone;                       // which pieces the player has taken away
        bool _fell;                      // the melons have come down by themselves, and what burst is still lying there
        float _touch;                    // a finger is on it: it shakes a little
        float _angle, _spin;             // the bell and the gate swing: how far, and how fast (degrees)
        float? _held;                    // ... and how far the hand holds them
        /// <summary>The clapper strikes: where, and how hard (0..1).</summary>
        public static System.Action<Vector3, float> Dong;

        static readonly Dictionary<string, Mesh> _meshes = new Dictionary<string, Mesh>();

        /// <summary>How high above the ground to aim at it.</summary>
        public static float Lift(PropType t) => t switch { PropType.ChapelBell => 2.3f, PropType.ShopSign => 2.2f, PropType.GoatGate => 0.8f, _ => 1.1f };
        /// <summary>How big a ring goes round it.</summary>
        public static float Ring(PropType t) => t switch { PropType.Laundry => 2.6f, PropType.ShopSign => 2.2f, PropType.Barrels => 1.9f, PropType.MelonStall => 1.9f, _ => 1.6f };

        public ToyView(Prop p, Transform parent)
        {
            _type = p.type;
            _go = new GameObject("Toy_" + p.type);
            _root = _go.transform;
            _root.SetParent(parent, false);
            _root.position = TerrainBuilder.Ground(p.pos);
            _root.rotation = Quaternion.Euler(0, p.type switch
            {
                PropType.Barrels => -32f, PropType.ShopSign => -63.4f, PropType.GoatGate => -95.7f, PropType.MelonStall => 18f, PropType.ChapelBell => 12f, PropType.Beehive => -140f, _ => -4f,
            }, 0);
            Body(_root, _type + "_frame", Frame, "props");
            switch (_type)
            {
                case PropType.ChapelBell: Moving("bell", new Vector3(0, 2.62f, 0), Bell, "bell"); break;
                case PropType.Beehive: Moving("hive", new Vector3(0, 0.62f, 0), Hive, "props"); break;
                case PropType.ShopSign: Moving("sign", new Vector3(-0.62f, 2.78f, 0), Sign, "props"); break;
                case PropType.GoatGate: Moving("gate", new Vector3(-1.06f, 0, 0), Gate, "props"); break;
                case PropType.Laundry:
                    Cloth(0, -1.22f, 1.25f, 1.25f, new Color(0.97f, 0.96f, 0.92f));
                    Cloth(1, -0.12f, 0.62f, 0.85f, new Color(0.80f, 0.34f, 0.28f));
                    Cloth(2, 0.62f, 0.60f, 0.95f, new Color(0.36f, 0.52f, 0.72f));
                    Cloth(3, 1.42f, 0.80f, 1.15f, new Color(0.98f, 0.90f, 0.70f));
                    break;
            }
        }

        // ------------------------------------------------------------------ building

        static Mesh MeshOf(string key, System.Action<MeshKit> build)
        {
            if (_meshes.TryGetValue(key, out var m) && m) return m;
            var k = new MeshKit(); build(k);
            return _meshes[key] = k.ToMesh("Toy_" + key);
        }

        static Material Mat(string key) => key == "bell" ? Mats.Stylized("bell", rim: 0.5f, gloss: 0.5f) : key == "cloth" ? Mats.Stylized("cloth", wind: 2f, rim: 0.3f, wrap: 0.8f, snow: 0) : Mats.Stylized("props", rim: 0.3f);

        static Transform Body(Transform on, string key, System.Action<MeshKit> build, string mat)
        {
            on.gameObject.AddComponent<MeshFilter>().sharedMesh = MeshOf(key, build);
            on.gameObject.AddComponent<MeshRenderer>().sharedMaterial = Mat(mat);
            return on;
        }

        void Moving(string key, Vector3 at, System.Action<MeshKit> build, string mat)
        {
            _part = new GameObject(key).transform;
            _part.SetParent(_root, false);
            _part.localPosition = _partAt = at;
            Body(_part, key, build, mat);
        }

        void Cloth(int i, float x, float w, float h, Color col)
        {
            var t = new GameObject("cloth" + i).transform;
            t.SetParent(_root, false);
            t.localPosition = new Vector3(x, 1.93f - 0.1f * Mathf.Cos(x * 0.75f), 0);
            Body(t, $"cloth{i}", k => Hang(k, w, h, col, i == 1 ? 1 : i == 2 ? 2 : 0), "cloth");
            _cloths.Add(t); _clothAt.Add(t.localPosition);
        }

        /// <summary>Something hung up by its top edge, seen from both sides, loosest at the bottom.</summary>
        static void Hang(MeshKit k, float w, float h, Color col, int cut)
        {
            const int N = 4;
            void Strip(float x0, float x1, float y0, float y1)
            {
                for (int i = 0; i < N; i++)
                {
                    float a = i / (float)N, b = (i + 1) / (float)N;
                    float ya = Mathf.Lerp(y0, y1, a), yb = Mathf.Lerp(y0, y1, b);
                    float sa = -ya / h, sb = -yb / h;
                    var p0 = new Vector3(x0, ya, 0); var p1 = new Vector3(x1, ya, 0); var p2 = new Vector3(x1, yb, 0); var p3 = new Vector3(x0, yb, 0);
                    k.Tri(p0, p1, p2, col, sa, sa, sb); k.Tri(p0, p2, p3, col, sa, sb, sb);
                    k.Tri(p0, p2, p1, col * 0.9f, sa, sb, sa); k.Tri(p0, p3, p2, col * 0.9f, sa, sb, sb);
                }
            }
            if (cut == 0) Strip(-w / 2, w / 2, 0, -h);                                   // a sheet
            else if (cut == 1) { Strip(-w * 0.3f, w * 0.3f, 0, -h); Strip(-w * 0.75f, -w * 0.3f, -0.02f, -h * 0.34f); Strip(w * 0.3f, w * 0.75f, -0.02f, -h * 0.34f); }   // a shirt
            else { Strip(-w * 0.5f, w * 0.5f, 0, -h * 0.3f); Strip(-w * 0.5f, -w * 0.06f, -h * 0.3f, -h); Strip(w * 0.06f, w * 0.5f, -h * 0.3f, -h); }                       // trousers
            for (int s = -1; s <= 1; s += 2) k.Box(new Vector3(s * w * 0.28f, 0.03f, 0), new Vector3(0.04f, 0.13f, 0.05f), Palette.PlasterWarm);
        }

        static void Post(MeshKit k, float x, float z, float h, float thick, Color c)
        {
            k.Box(new Vector3(x, h * 0.5f, z), new Vector3(thick, h, thick), c);
            k.Pyramid(new Vector3(x, h, z), thick * 1.5f, thick * 0.8f, c * 0.85f);
        }

        void Frame(MeshKit k)
        {
            var wood = Palette.Timber * 1.35f; var pale = Palette.Timber * 1.9f;
            switch (_type)
            {
                case PropType.Barrels:
                    // a low rack that ought to have had a second wedge
                    k.Box(new Vector3(0, 0.05f, -0.34f), new Vector3(0.14f, 0.1f, 0.14f), wood);
                    k.Box(new Vector3(-0.32f, 0.05f, 0), new Vector3(0.12f, 0.1f, 3.0f), wood);
                    k.Box(new Vector3(0.32f, 0.05f, 0), new Vector3(0.12f, 0.1f, 3.0f), wood);
                    break;
                case PropType.ShopSign:
                    Post(k, -1.9f, 0, 3.1f, 0.18f, wood); Post(k, 1.9f, 0, 3.1f, 0.18f, wood);
                    k.Box(new Vector3(0, 2.92f, 0), new Vector3(4.1f, 0.16f, 0.16f), wood);
                    k.M = Matrix4x4.TRS(new Vector3(-1.62f, 2.62f, 0), Quaternion.Euler(0, 0, -45), Vector3.one); k.Box(Vector3.zero, new Vector3(0.09f, 0.75f, 0.09f), wood);
                    k.M = Matrix4x4.TRS(new Vector3(1.62f, 2.62f, 0), Quaternion.Euler(0, 0, 45), Vector3.one); k.Box(Vector3.zero, new Vector3(0.09f, 0.75f, 0.09f), wood);
                    k.M = Matrix4x4.identity;
                    break;
                case PropType.Laundry:
                    Post(k, -2.1f, 0, 2.1f, 0.13f, wood); Post(k, 2.1f, 0, 2.1f, 0.13f, wood);
                    for (int s = -1; s <= 1; s += 2) k.Box(new Vector3(s * 2.1f, 1.94f, 0), new Vector3(0.09f, 0.09f, 0.7f), wood);
                    for (int i = 0; i < 8; i++)
                    {
                        float a = -2.1f + i * 0.525f, b = a + 0.525f;
                        float ya = 1.96f - 0.1f * Mathf.Cos(a * 0.75f), yb = 1.96f - 0.1f * Mathf.Cos(b * 0.75f);
                        k.M = Matrix4x4.TRS(new Vector3((a + b) / 2, (ya + yb) / 2, 0), Quaternion.Euler(0, 0, Mathf.Atan2(yb - ya, b - a) * Mathf.Rad2Deg), Vector3.one);
                        k.Box(Vector3.zero, new Vector3(0.54f, 0.025f, 0.025f), Palette.Plaster);
                    }
                    k.M = Matrix4x4.identity;
                    k.Cylinder(new Vector3(-1.4f, 0, 0.75f), 0.3f, 0.32f, 10, new Color(0.70f, 0.50f, 0.28f), new Color(0.95f, 0.94f, 0.90f), 0.38f);
                    break;
                case PropType.MelonStall:
                {
                    k.Box(new Vector3(0, 0.62f, 0), new Vector3(2.5f, 0.1f, 1.25f), pale);
                    k.Box(new Vector3(0, 0.74f, 0.6f), new Vector3(2.5f, 0.16f, 0.08f), wood);
                    for (int s = -1; s <= 1; s += 2) { k.Box(new Vector3(s * 1.15f, 0.3f, 0.5f), new Vector3(0.11f, 0.6f, 0.11f), wood); k.Box(new Vector3(s * 1.15f, 1.2f, -0.52f), new Vector3(0.11f, 2.4f, 0.11f), wood); k.Box(new Vector3(s * 1.15f, 1.05f, 0.5f), new Vector3(0.09f, 2.1f, 0.09f), wood); }
                    var red = new Color(0.82f, 0.27f, 0.22f); var cream = new Color(0.97f, 0.94f, 0.85f);
                    for (int i = 0; i < 7; i++)
                    {
                        float x0 = -1.4f + i * 0.4f, x1 = x0 + 0.4f; var c = i % 2 == 0 ? red : cream;
                        Vector3 a = new Vector3(x0, 2.46f, -0.72f), b = new Vector3(x1, 2.46f, -0.72f), d = new Vector3(x1, 2.08f, 0.86f), e = new Vector3(x0, 2.08f, 0.86f);
                        k.Quad(a, e, d, b, c); k.Quad(a, b, d, e, c * 0.7f);
                        k.Tri(e, new Vector3((x0 + x1) / 2, 1.88f, 0.88f), d, c); k.Tri(e, d, new Vector3((x0 + x1) / 2, 1.88f, 0.88f), c * 0.8f);
                    }
                    k.Box(new Vector3(1.75f, 0.24f, 0.2f), new Vector3(0.7f, 0.48f, 0.6f), pale, wood);
                    break;
                }
                case PropType.ChapelBell:
                    for (int x = -1; x <= 1; x += 2) for (int z = -1; z <= 1; z += 2) k.Box(new Vector3(x * 0.68f, 1.45f, z * 0.68f), new Vector3(0.16f, 2.9f, 0.16f), wood);
                    for (int s = -1; s <= 1; s += 2) { k.Box(new Vector3(0, 2.84f, s * 0.68f), new Vector3(1.6f, 0.14f, 0.16f), wood); k.Box(new Vector3(s * 0.68f, 2.84f, 0), new Vector3(0.16f, 0.14f, 1.6f), wood); k.Box(new Vector3(0, 0.55f, s * 0.68f), new Vector3(1.4f, 0.09f, 0.09f), wood); }
                    k.Box(new Vector3(0, 2.8f, 0), new Vector3(1.4f, 0.12f, 0.12f), Palette.Timber);
                    k.Box(new Vector3(0, 0.09f, 0), new Vector3(1.9f, 0.18f, 1.9f), Palette.Stone);
                    k.Pyramid(new Vector3(0, 2.92f, 0), 2.1f, 1.15f, Palette.TileSlate * 1.25f);
                    k.Box(new Vector3(0, 4.15f, 0), new Vector3(0.05f, 0.4f, 0.05f), Palette.Brass); k.Box(new Vector3(0, 4.22f, 0), new Vector3(0.24f, 0.05f, 0.05f), Palette.Brass);
                    break;
                case PropType.Beehive:
                    k.Box(new Vector3(0, 0.56f, 0), new Vector3(1.15f, 0.1f, 1.15f), pale);
                    for (int x = -1; x <= 1; x += 2) for (int z = -1; z <= 1; z += 2) k.Box(new Vector3(x * 0.42f, 0.27f, z * 0.42f), new Vector3(0.11f, 0.54f, 0.11f), wood);
                    break;
                case PropType.GoatGate:
                    Post(k, -1.2f, 0, 1.55f, 0.2f, wood); Post(k, 1.2f, 0, 1.55f, 0.2f, wood);
                    break;
            }
        }

        static void Bell(MeshKit k)
        {
            // hangs from its own top, so swinging it is one turn
            var brass = Palette.Brass * 1.15f;
            k.Box(new Vector3(0, -0.06f, 0), new Vector3(0.14f, 0.16f, 0.14f), Palette.Iron);
            k.Cylinder(new Vector3(0, -0.34f, 0), 0.26f, 0.2f, 12, brass, null, 0.14f);
            k.Cylinder(new Vector3(0, -0.66f, 0), 0.34f, 0.32f, 12, brass, null, 0.26f);
            k.Cylinder(new Vector3(0, -0.80f, 0), 0.46f, 0.14f, 12, brass * 1.08f, null, 0.34f);
            k.Box(new Vector3(0, -0.84f, 0), new Vector3(0.13f, 0.18f, 0.13f), Palette.Iron);
            k.Box(new Vector3(0.30f, -1.05f, 0), new Vector3(0.035f, 1.7f, 0.035f), Palette.PlasterWarm);
            k.Box(new Vector3(0.30f, -1.92f, 0), new Vector3(0.09f, 0.16f, 0.09f), new Color(0.75f, 0.25f, 0.2f));
        }

        static void Hive(MeshKit k)
        {
            // coils of straw, each a little smaller than the one below
            var straw = new Color(0.90f, 0.70f, 0.34f);
            float y = 0;
            for (int i = 0; i < 7; i++)
            {
                float u = i / 7f, r = 0.52f * Mathf.Sqrt(1 - u * u * 0.94f), h = 0.135f;
                k.Cylinder(new Vector3(0, y, 0), r * 0.94f, h * 0.5f, 14, straw * (i % 2 == 0 ? 0.92f : 1f), null, r);
                k.Cylinder(new Vector3(0, y + h * 0.5f, 0), r, h * 0.5f, 14, straw * (i % 2 == 0 ? 1f : 1.06f), null, r * 0.93f);
                y += h;
            }
            k.Cone(new Vector3(0, y - 0.02f, 0), 0.13f, 0.16f, 8, straw);
            k.Box(new Vector3(0, 0.12f, 0.50f), new Vector3(0.2f, 0.13f, 0.08f), new Color(0.20f, 0.13f, 0.09f));
        }

        static void Sign(MeshKit k)
        {
            // hangs by its left-hand chain; the other one gave up long ago
            var board = new Color(0.86f, 0.68f, 0.42f); var rim = Palette.Timber * 1.2f;
            k.Box(new Vector3(0, -0.12f, 0), new Vector3(0.035f, 0.26f, 0.035f), Palette.Iron);
            k.Box(new Vector3(1.24f, -0.16f, 0), new Vector3(0.035f, 0.16f, 0.035f), Palette.Iron);
            k.Box(new Vector3(0.62f, -0.70f, 0), new Vector3(1.62f, 0.92f, 0.10f), rim);
            k.Box(new Vector3(0.62f, -0.70f, 0), new Vector3(1.44f, 0.74f, 0.13f), board);
            // a boot, on both sides
            var boot = new Color(0.45f, 0.24f, 0.16f); var sole = new Color(0.20f, 0.13f, 0.10f);
            for (int s = -1; s <= 1; s += 2)
            {
                float z = s * 0.075f;
                k.Box(new Vector3(0.48f, -0.60f, z), new Vector3(0.26f, 0.42f, 0.03f), boot);
                k.Box(new Vector3(0.62f, -0.86f, z), new Vector3(0.54f, 0.18f, 0.03f), boot);
                k.Box(new Vector3(0.62f, -0.97f, z), new Vector3(0.58f, 0.05f, 0.03f), sole);
                k.Box(new Vector3(0.48f, -0.41f, z), new Vector3(0.32f, 0.07f, 0.035f), new Color(0.85f, 0.32f, 0.24f));
            }
        }

        static void Gate(MeshKit k)
        {
            var pale = Palette.Timber * 2.0f;
            for (int i = 0; i < 4; i++) k.Box(new Vector3(1.05f, 0.24f + i * 0.28f, 0), new Vector3(2.05f, 0.09f, 0.07f), pale);
            for (int i = 0; i < 3; i++) k.Box(new Vector3(0.08f + i * 0.97f, 0.66f, 0), new Vector3(0.1f, 1.06f, 0.09f), pale * 0.9f);
            k.M = Matrix4x4.TRS(new Vector3(1.05f, 0.66f, 0.05f), Quaternion.Euler(0, 0, 24), Vector3.one);
            k.Box(Vector3.zero, new Vector3(2.0f, 0.08f, 0.05f), pale * 0.92f);
            k.M = Matrix4x4.identity;
        }

        // ------------------------------------------------------------------ taking it apart

        /// <summary>Whether this piece is still in its place.</summary>
        public bool Has(int piece) => (_gone & (1 << piece)) == 0 && (_state == 0 || _state > World.ByHand || (_state > 0 && World.Pieces(_type) == 1));
        public void Take(int piece) => _gone |= 1 << piece;
        /// <summary>A finger is on it.</summary>
        public void Touch() => _touch = 1;
        /// <summary>The hand has the rope (degrees) or the gate (0 shut, 1 wide open); null: it has let go.</summary>
        public void Hold(float? to) => _held = to;
        /// <summary>How far the gate stands open right now, 0..1.</summary>
        public float Open => _angle / -112f;

        /// <summary>Which piece comes away when somebody takes hold of this one: a stack is taken down from the top.</summary>
        public int Next(int touched)
        {
            if (_type == PropType.Laundry) return touched;
            for (int i = World.Pieces(_type) - 1; i >= 0; i--) if (Has(i)) return i;
            return 0;
        }

        /// <summary>Where the middle of a piece is while it is in its place, and how it is turned.</summary>
        public (Vector3 at, Quaternion turn) Place(int piece)
        {
            switch (_type)
            {
                case PropType.Barrels: return (_root.position + _root.rotation * Stacked(piece), _root.rotation);
                case PropType.MelonStall: return (_root.position + _root.rotation * Heaped(piece), _root.rotation);
                case PropType.Laundry: return (_cloths[piece].TransformPoint(Piece(LooseKind.Cloth, piece).middle), _cloths[piece].rotation);
                case PropType.Beehive: return (_part.TransformPoint(Piece(LooseKind.Hive, 0).middle), _part.rotation);
                case PropType.ShopSign: return (_part.TransformPoint(Piece(LooseKind.Sign, 0).middle), _part.rotation);
                case PropType.ChapelBell: return (_part.TransformPoint(new Vector3(0.15f, -1.2f, 0)), _part.rotation);
                default: return (_part.TransformPoint(new Vector3(1.3f, 0.7f, 0)), _part.rotation);
            }
        }

        readonly List<Fallen> _lying = new List<Fallen>();

        /// <param name="rolled">Where the barrels that ran have come to rest.</param>
        public List<Fallen> Lying(List<Fallen> rolled)
        {
            _lying.Clear();
            if (_state != 1) return _lying;
            var turn = _root.rotation;
            if (_type == PropType.Barrels)
            {
                for (int i = 0; i < 3; i++)
                {
                    var (local, yaw, roll) = Leans(i, 1);
                    _lying.Add(new Fallen { piece = i, at = _root.position + turn * local, turn = turn * Quaternion.Euler(0, yaw, 0), spin = roll });
                }
                for (int i = 0; i < rolled.Count && i < 3; i++) { var f = rolled[i]; f.piece = 5 - i; _lying.Add(f); }
            }
            else if (_type == PropType.MelonStall)
                for (int i = 0; i < 17; i++) if (!Bursts(i)) _lying.Add(new Fallen { piece = i, at = Strewn(i), turn = turn * Quaternion.Euler(i * 31f, i * 67f, 0) });
            return _lying;
        }

        /// <summary>A barrel of the lowest row, when those above it have gone and it has a little more room (0..1).</summary>
        static (Vector3 local, float yaw, float roll) Leans(int i, float spread)
        {
            var local = Stacked(i); local.z *= 1 + spread * 0.32f;
            return (local, i == 2 ? spread * 14f : 0, i * 40f + spread * (i - 1) * 40f);
        }

        /// <summary>Where a melon ends up when the whole heap comes down, and whether it survives that.</summary>
        static Vector3 Strewn(int i)
        {
            float ang = Hash(i, 1) * Mathf.PI * 2, r = 0.5f + Hash(i, 2) * 3.0f;
            return TerrainBuilder.Ground(VillageLayout.MelonPatch.x + Mathf.Cos(ang) * r, VillageLayout.MelonPatch.z + Mathf.Sin(ang) * r) + Vector3.up * 0.22f;
        }
        static bool Bursts(int i) => i % 3 != 0;

        static void Halves(int i, Vector3 at, Herd herd)
        {
            var low = at + Vector3.down * 0.13f; float turnTo = i * 77f;
            var aside = Quaternion.Euler(0, turnTo, 0) * Vector3.right * 0.27f;
            herd.Thing(Beast.MelonHalf, low + aside, Quaternion.Euler(12f, turnTo, -16f), 1f, Color.white);
            herd.Thing(Beast.MelonHalf, low - aside, Quaternion.Euler(-14f, turnTo + 60f, 18f), 0.95f, Color.white);
        }

        /// <summary>Where the gate hangs, and which way it lies when it is shut.</summary>
        public (Vector3 at, Vector3 along) Hinge => (_root.TransformPoint(_partAt), _root.right);

        static readonly float[] ClothHigh = { 1.25f, 0.85f, 0.95f, 1.15f };

        /// <summary>One piece on its own: what it looks like, and where its middle is.</summary>
        public static (Mesh mesh, Material mat, Vector3 middle) Piece(LooseKind kind, int piece) => kind switch
        {
            LooseKind.Cloth => (_meshes[$"cloth{piece}"], Mat("cloth"), new Vector3(0, -ClothHigh[piece] * 0.5f, 0)),
            LooseKind.Hive => (MeshOf("hive", Hive), Mat("props"), new Vector3(0, 0.48f, 0)),
            _ => (MeshOf("sign", Sign), Mat("props"), new Vector3(0.62f, -0.70f, 0)),
        };

        const float Cask = 0.45f;
        /// <summary>Three barrels, two on top of them, one on top of those.</summary>
        static Vector3 Stacked(int i)
        {
            int row = i < 3 ? 0 : i < 5 ? 1 : 2;
            return new Vector3(0, Cask + 0.09f + row * 0.79f, row == 0 ? (i - 1) * 0.92f : row == 1 ? (i == 3 ? -0.46f : 0.46f) : 0);
        }
        /// <summary>A heap of melons on the table: ten below, five above, two on top.</summary>
        static Vector3 Heaped(int i) => i < 10 ? new Vector3(-0.92f + (i % 5) * 0.46f, 0.88f, i < 5 ? -0.24f : 0.24f)
            : i < 15 ? new Vector3(-0.92f + (i - 10) * 0.46f, 1.2f, 0) : new Vector3(-0.23f + (i - 15) * 0.46f, 1.5f, 0);

        // ------------------------------------------------------------------ every frame

        /// <summary>Somebody's head was in the way.</summary>
        public void Bonked() => _bonked = true;

        static float Bounce(float x) { x = Mathf.Clamp01(x); if (x < 0.6f) return x * x / 0.36f; float y = (x - 0.8f) / 0.2f; return 1 - 0.14f * (1 - y * y); }
        static float Hash(int a, int b) => Mayhem.Hash(a, b);

        /// <param name="step">Seconds of acting time since the last frame (none while the game is paused).</param>
        public void Tick(World w, Prop p, double t, float step, Herd herd, Mayhem mayhem)
        {
            if (_state != p.state)
            {
                bool first = _state < 0;
                _state = p.state;
                _since = first ? 99 : 0;
                if (_state <= World.ByHand) { _gone = 0; _fell = _state == 1; }
                else for (int i = World.Pieces(_type) - 1, left = World.Taken(p) - Bits(_gone); i >= 0 && left > 0; i--) if ((_gone & (1 << i)) == 0) { _gone |= 1 << i; left--; }
                if (_type == PropType.ChapelBell && _state != 0 && !first && !_held.HasValue) _spin += 270;
                if (_state == 0) { _bonked = false; if (!first) DebrisFx.Spawn(_root.position + Vector3.up * 0.8f, Palette.PlasterWarm, 3, 1.5f); }
            }
            _since += step;
            _touch = Mathf.Max(0, _touch - Time.unscaledDeltaTime * 3.2f);
            bool off = _state != 0, byHand = _state > World.ByHand;
            float shake = _touch > 0 ? Mathf.Sin(Time.unscaledTime * 46f) * _touch : 0;
            switch (_type)
            {
                case PropType.Barrels: if (byHand || !off) Rest(6, Beast.Barrel, shake, herd); else Barrels(p, t, herd); break;
                case PropType.MelonStall: 
                    if (off && !byHand) { Melons(p, t, herd, mayhem); break; }
                    if (!_fell || t - p.placedTime > World.MelonsLie) _burst = 0;
                    else for (int i = 0; i < 17; i++) if (Bursts(i)) Halves(i, Strewn(i), herd);     // the whole ones have been taken up
                    Rest(17, Beast.Melon, shake, herd);
                    break;
                case PropType.ChapelBell:
                {
                    Swing(_held.HasValue ? Time.unscaledDeltaTime : step, _held ?? 0, _held.HasValue ? 90f : 25f, _held.HasValue ? 11f : 0.42f, true);
                    _part.localRotation = Quaternion.Euler(0, 0, _angle + Mathf.Sin(Time.time * 1.1f) * 1.4f + shake * 3f);
                    break;
                }
                case PropType.Beehive:
                {
                    if (_part.gameObject.activeSelf == byHand) _part.gameObject.SetActive(!byHand);
                    float k = off ? Bounce(_since / 0.75f) : 0;
                    float shiver = shake * 5f + (off || step <= 0 ? 0 : Mathf.Max(0, Mathf.Sin(Time.time * 0.9f) - 0.96f) * 25f * Mathf.Sin(Time.time * 40f) * 1.5f);
                    _part.localPosition = _partAt + new Vector3(0, -0.34f * k, 1.0f * k);
                    _part.localRotation = Quaternion.Euler(104f * k, 0, shiver);
                    Bees(off ? 0 : 4);
                    break;
                }
                case PropType.ShopSign:
                    if (_part.gameObject.activeSelf == byHand) _part.gameObject.SetActive(!byHand);
                    if (!byHand) SignMoves(off);
                    if (shake != 0) _part.localRotation *= Quaternion.Euler(0, 0, shake * 5f);
                    break;
                case PropType.GoatGate:
                {
                    Swing(_held.HasValue ? Time.unscaledDeltaTime : Mathf.Max(step, off ? 0 : Time.unscaledDeltaTime), -112f * (_held ?? (off ? 1 : 0)), _held.HasValue ? 140f : 72f, _held.HasValue ? 20f : 6.5f, false);
                    _part.localRotation = Quaternion.Euler(0, _angle + shake * 4f, 0);   // outwards: goats push
                    break;
                }
                case PropType.Laundry:
                    for (int i = 0; i < _cloths.Count; i++)
                    {
                        // off they go, one peg after another, over the rooftops (or one by one, into somebody's hand)
                        float s = off && !byHand ? _since - i * 0.16f : -1;
                        bool show = byHand ? (_gone & (1 << i)) == 0 : !off || s < 1.7f;
                        if (_cloths[i].gameObject.activeSelf != show) _cloths[i].gameObject.SetActive(show);
                        if (!show) continue;
                        if (s <= 0) { _cloths[i].localPosition = _clothAt[i]; _cloths[i].localRotation = Quaternion.Euler(shake * 14f, 0, 0); continue; }
                        _cloths[i].localPosition = _clothAt[i] + new Vector3(Mathf.Sin(s * 3f + i) * 0.8f, s * 1.2f + s * s * 1.6f, s * 3.2f + s * s * (3f + i * 0.6f));
                        _cloths[i].localRotation = Quaternion.Euler(-70f * Mathf.Clamp01(s * 2) + Mathf.Sin(s * 9f) * 24f, s * 60f * (i % 2 == 0 ? 1 : -1), Mathf.Sin(s * 7f + i) * 22f);
                    }
                    break;
            }
        }

        static int Bits(int m) { int n = 0; for (; m != 0; m &= m - 1) n++; return n; }

        /// <summary>What hangs on a hinge: drawn to where it is held, or to where it hangs by itself.</summary>
        void Swing(float step, float to, float pull, float slow, bool rings)
        {
            for (float left = Mathf.Min(step, 0.12f); left > 1e-5f; left -= 1 / 90f)
            {
                float h = Mathf.Min(left, 1 / 90f), was = _angle;
                _spin += ((to - _angle) * pull - _spin * slow) * h;
                _angle += _spin * h;
                const float Lip = 24f;
                if (rings && Mathf.Abs(_angle) >= Lip && Mathf.Abs(was) < Lip && Mathf.Abs(_spin) > 30f) Dong?.Invoke(_part.position, Mathf.Clamp01(Mathf.Abs(_spin) / 260f));
            }
        }

        /// <summary>What is still in its place, neatly.</summary>
        void Rest(int count, Beast what, float shake, Herd herd)
        {
            for (int i = 0; i < count; i++)
            {
                if ((_gone & (1 << i)) != 0) continue;
                var local = what == Beast.Barrel ? Stacked(i) : Heaped(i);
                local.x += shake * 0.035f * local.y;
                herd.Thing(what, _root.position + _root.rotation * local, _root.rotation * (what == Beast.Barrel ? Quaternion.Euler(i * 40f, 0, 0) : Quaternion.Euler(i * 31f, i * 67f, i * 13f)), 1f, Color.white);
            }
        }

        void Bees(int n)
        {
            if (CitizenView.Sprites == null || (_root.position - CitizenView.CameraPos).sqrMagnitude > 90 * 90) return;
            Mayhem.Swarm(_root.position + Vector3.up * 1.15f, n, 0.95f, 0.24f, 1f);
        }

        void SignMoves(bool off)
        {
            if (!off)
            {
                _part.localPosition = _partAt;
                _part.localRotation = Quaternion.Euler(Mathf.Sin(Time.time * 1.3f) * 4f, 0, -7f + Mathf.Sin(Time.time * 0.9f) * 2.5f);
                return;
            }
            if (_state == 1)
            {
                // by one nail, creaking, waiting for a head
                float fall = 1 - Mathf.Exp(-_since * 3f) * Mathf.Cos(_since * 7f);
                _part.localPosition = _partAt;
                _part.localRotation = Quaternion.Euler(Mathf.Sin(Time.time * 2.1f) * 6f, 0, -7f - 46f * fall + Mathf.Sin(Time.time * 3.1f) * 5f);
                return;
            }
            // down it comes: straight to the ground, or by way of somebody's head
            Vector3 lies = new Vector3(-0.3f, 0.09f, 1.15f); var flat = Quaternion.Euler(-90f, 0, 18f);
            if (_bonked)
            {
                if (_since < 0.2f) { float k = _since / 0.2f; _part.localPosition = _partAt + Vector3.down * (0.35f * k * k); _part.localRotation = Quaternion.Euler(0, 0, -7f); }
                else
                {
                    float k = Mathf.Clamp01((_since - 0.2f) / 0.62f);
                    _part.localPosition = Vector3.Lerp(_partAt + Vector3.down * 0.35f, lies, k) + Vector3.up * (4f * k * (1 - k) * 0.75f);
                    _part.localRotation = Quaternion.Slerp(Quaternion.Euler(0, 0, -7f), flat, k * k) * Quaternion.Euler(0, 0, (1 - k) * k * 260f);
                }
            }
            else
            {
                float k = Bounce(_since / 0.7f);
                _part.localPosition = Vector3.Lerp(_partAt, lies, k); _part.localRotation = Quaternion.Slerp(Quaternion.Euler(0, 0, -7f), flat, k);
            }
        }

        void Barrels(Prop p, double t, Herd herd)
        {
            var turn = _root.rotation;
            // the three that go are drawn by whoever follows the runners; here is the stack they leave behind
            int gone = 0;
            for (int i = 0; i < 3; i++) if (t >= p.placedTime + 20 + i * 45) gone++;
            float shake = gone < 3 ? Mathf.Sin(Time.time * 60f) * 0.03f : 0;
            float spread = Mathf.Clamp01((_since - 0.5f) * 2f);
            for (int i = 0; i < 6; i++)
            {
                int row = i < 3 ? 0 : i < 5 ? 1 : 2;
                if (gone > 0 && i == 5) continue;
                if (gone > 1 && i == 4) continue;
                if (gone > 2 && i == 3) continue;
                var (local, yaw, roll) = row == 0 ? Leans(i, spread) : (Stacked(i), 0, i * 40f);
                local.x = shake * row;
                herd.Thing(Beast.Barrel, _root.position + turn * local, turn * Quaternion.Euler(roll, yaw, 0), 1f, Color.white);
            }
        }

        void Melons(Prop p, double t, Herd herd, Mayhem mayhem)
        {
            var turn = _root.rotation;
            if (t - p.placedTime > World.MelonsLie) return;   // swept up
            for (int i = 0; i < 17; i++)
            {
                int layer = i < 10 ? 0 : i < 15 ? 1 : 2;
                var local = Heaped(i);
                float s = _since - (2 - layer) * 0.12f - Hash(i, 3) * 0.5f;
                var from = _root.position + turn * local;
                if (s <= 0) { herd.Thing(Beast.Melon, from, turn * Quaternion.Euler(i * 31f, i * 67f, i * 13f), 1f, Color.white); continue; }
                var to = Strewn(i);
                float k = Mathf.Clamp01(s / (0.55f + Hash(i, 4) * 0.3f));
                bool burst = Bursts(i) && k >= 1;
                if (!burst)
                {
                    var at = Vector3.Lerp(from, to, k); at.y = Mathf.Lerp(from.y, to.y, k * k) + 4 * k * (1 - k) * 0.55f;
                    herd.Thing(Beast.Melon, at, turn * Quaternion.Euler((1 - k) * 700f + i * 31f, i * 67f, 0), 1f, Color.white);
                }
                else
                {
                    // splat
                    if ((_burst & (1 << i)) == 0) { _burst |= 1 << i; if (_since < 4) mayhem.Juice(to, 9); }
                    Halves(i, to, herd);
                }
            }
        }
    }

    /// <summary>
    /// Draws whatever is on the loose: barrels, goats, a rain of frogs, a shower of coins, cross bees, a falling star, a
    /// bedsheet in search of a head. Nearly all of it is worked out from the simulation's own clock, so it pauses, speeds up
    /// and replays with everything else.
    /// </summary>
    public sealed class Mayhem
    {
        readonly Herd _herd;
        readonly Transform _root;
        readonly ParticleSystem _confetti, _trail, _splash;
        readonly Light _light;
        readonly HashSet<int> _landed = new HashSet<int>();

        sealed class Sheet { public Vector3 from; public CitizenView to; public float age; public Transform cloth; }
        readonly List<Sheet> _sheets = new List<Sheet>();
        static Mesh _sheetMesh;

        /// <summary>A repeatable random number, 0 to 1.</summary>
        public static float Hash(int a, int b)
        {
            uint h = (uint)(a * 374761393 + b * 668265263); h = (h ^ (h >> 13)) * 1274126177u; h ^= h >> 16;
            return (h & 0xFFFFFF) / (float)0x1000000;
        }

        public Mayhem(Transform parent, Herd herd)
        {
            _herd = herd;
            _root = new GameObject("Mayhem").transform;
            _root.SetParent(parent, false);
            var c = Fx.LeafCfg;
            c.rate = 0; c.max = 500; c.gravity = 0.45f; c.noise = 1.2f; c.shape = 1; c.shapeType = ParticleSystemShapeType.Sphere; c.life0 = 1.6f; c.life1 = 3f; c.radius = 0.4f; c.speed0 = 0; c.speed1 = 0;
            _confetti = Fx.Make(_root, "Confetti", c);
            var g = Fx.GlimmerCfg; g.rate = 0; g.max = 500; g.size0 = 0.25f; g.size1 = 0.8f; g.life0 = 0.6f; g.life1 = 1.6f; g.radius = 0.9f;
            _trail = Fx.Make(_root, "StarTrail", g);
            var s = Fx.SparkCfg; s.rate = 0; s.max = 260; s.additive = false; s.stretch = false; s.c0 = new Color(0.95f, 0.32f, 0.30f, 1); s.c1 = new Color(1f, 0.55f, 0.45f, 1); s.speed0 = 1.5f; s.speed1 = 4f; s.size0 = 0.08f; s.size1 = 0.2f; s.gravity = 1.2f;
            _splash = Fx.Make(_root, "Juice", s);
            _light = Fx.PointLight(_root, new Color(1f, 0.92f, 0.65f), 30, 0, Vector3.zero);
        }

        static readonly Color[] Party = { new Color(1f, 0.80f, 0.25f), new Color(0.95f, 0.35f, 0.35f), new Color(0.35f, 0.70f, 1f), new Color(0.45f, 0.85f, 0.45f), new Color(0.90f, 0.50f, 0.95f), Color.white };

        /// <summary>Hurrah.</summary>
        public void Confetti(Vector3 at, int n)
        {
            for (int i = 0; i < n; i++)
            {
                var v = Random.insideUnitSphere * 3.4f; v.y = Mathf.Abs(v.y) * 1.6f + 3.2f;
                _confetti.Emit(new ParticleSystem.EmitParams { position = at + Random.insideUnitSphere * 0.5f, velocity = v, startColor = Party[i % Party.Length], startSize = Random.Range(0.16f, 0.34f), startLifetime = Random.Range(1.4f, 2.8f) }, 1);
            }
        }

        public void Juice(Vector3 at, int n) { _splash.transform.position = at; _splash.Emit(n); }

        readonly List<(Vector3 at, float turn, float until)> _halves = new List<(Vector3, float, float)>();
        /// <summary>A melon bursts, and its two halves lie there for a while.</summary>
        public void Burst(Vector3 at)
        {
            Juice(at, 22);
            if (_halves.Count > 24) _halves.RemoveAt(0);
            _halves.Add((TerrainBuilder.Ground(at.x, at.z), Random.value * 360f, Time.time + 18f));
        }

        /// <summary>So many goats are out after the player's finger: they are not in the pasture, and not among the runners either.</summary>
        public int GoatsLed;
        /// <summary>The barrels that have run and come to rest, where they lie now.</summary>
        public readonly List<Fallen> Rolled = new List<Fallen>();

        /// <summary>The washing finds a head.</summary>
        public void SendSheet(Vector3 from, CitizenView to)
        {
            if (!_sheetMesh)
            {
                var k = new MeshKit(); var white = new Color(0.97f, 0.96f, 0.92f);
                const int N = 5;
                for (int i = 0; i < N; i++) for (int j = 0; j < N; j++)
                    {
                        Vector3 P(int a, int b) { float x = a / (float)N - 0.5f, z = b / (float)N - 0.5f; return new Vector3(x * 1.6f, Mathf.Sin(x * 5f) * 0.13f + Mathf.Cos(z * 6f) * 0.1f, z * 1.6f); }
                        k.Quad(P(i, j), P(i, j + 1), P(i + 1, j + 1), P(i + 1, j), white); k.Quad(P(i, j), P(i + 1, j), P(i + 1, j + 1), P(i, j + 1), white * 0.88f);
                    }
                _sheetMesh = k.ToMesh("FlyingSheet");
            }
            var go = new GameObject("Sheet");
            go.transform.SetParent(_root, false);
            go.AddComponent<MeshFilter>().sharedMesh = _sheetMesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = Mats.Stylized("cloth", wind: 2f, rim: 0.3f, wrap: 0.8f, snow: 0);
            go.transform.position = from;
            _sheets.Add(new Sheet { from = from, to = to, cloth = go.transform });
        }

        /// <summary>A few bees going round something, never quite the same way twice.</summary>
        public static void Swarm(Vector3 at, int n, float reach, float size, float strength)
        {
            float t = Time.time;
            for (int i = 0; i < n; i++)
            {
                float a = t * (2.4f + 0.5f * (i % 4)) + i * 2.1f;
                var off = new Vector3(Mathf.Cos(a) * reach, Mathf.Sin(a * 1.7f + i) * reach * 0.45f, Mathf.Sin(a * 0.9f + i * 0.7f) * reach);
                CitizenView.Sprites?.Picture(at + off, size * (1 + 0.15f * Mathf.Sin(t * 40f + i)), Feeling.Bee, strength, CitizenView.CameraFacing, Mathf.Sin(a) * 25f);
            }
        }

        public void Tick(World w, double t, float step)
        {
            Loose(w, t, step);
            Patches(w, t);
            for (int i = _halves.Count - 1; i >= 0; i--)
            {
                var (at, turnTo, until) = _halves[i];
                float left = until - Time.time;
                if (left <= 0) { _halves.RemoveAt(i); continue; }
                var aside = Quaternion.Euler(0, turnTo, 0) * Vector3.right * 0.27f; float size = Mathf.Clamp01(left * 2);
                _herd.Thing(Beast.MelonHalf, at + Vector3.up * 0.09f + aside, Quaternion.Euler(12f, turnTo, -16f), size, Color.white);
                _herd.Thing(Beast.MelonHalf, at + Vector3.up * 0.09f - aside, Quaternion.Euler(-14f, turnTo + 60f, 18f), 0.95f * size, Color.white);
            }
            for (int i = _sheets.Count - 1; i >= 0; i--)
            {
                var s = _sheets[i];
                s.age += step;
                float k = Mathf.Clamp01(s.age / 0.62f);
                bool lost = !s.to || !s.to.Visible;
                if (k >= 1 || lost)
                {
                    if (!lost) { s.to.Wear(false, 5.2f); s.to.Act("flail", 2.6f, true, "confused", 1.6f); }
                    Object.Destroy(s.cloth.gameObject);
                    _sheets.RemoveAt(i);
                    continue;
                }
                var to = s.to.HeadPosition;
                s.cloth.position = Vector3.Lerp(s.from, to, k * k * (3 - 2 * k)) + Vector3.up * (4 * k * (1 - k) * 2.4f);
                s.cloth.rotation = Quaternion.Euler(Mathf.Sin(s.age * 14f) * 28f, s.age * 160f, Mathf.Cos(s.age * 11f) * 24f);
            }
        }

        // ------------------------------------------------------------------ runners

        const float GoHome = 0.0165f;   // how fast they saunter back, in metres per second of village time

        readonly Dictionary<int, float> _faces = new Dictionary<int, float>();

        void Loose(World w, double t, float step)
        {
            if (w.Runners.Count == 0 && _faces.Count > 0) _faces.Clear();
            _herd.AllHome();
            Rolled.Clear();
            int goats = 0, pigs = 0, sheep = 0;
            Prop stack = null;
            foreach (var p in w.Props) if (p.type == PropType.Barrels) stack = p;
            foreach (var r in w.Runners)
            {
                if (t < r.start) continue;
                float len = Mathf.Max(0.1f, r.length), ran = World.RunnerDistance(r, t);
                if (r.kind == RunnerKind.Barrel)
                {
                    if (t > r.end && (stack == null || stack.state == 0 || r.start < stack.placedTime)) continue;   // somebody has rolled it back
                    float d = ran;
                    var at = Spot(r, d, out float yaw);
                    float bounce = Mathf.Abs(Mathf.Sin(d * 1.7f)) * 0.22f * (1 - d / len);
                    CitizenView.Sprites?.Shadow(at, 0.62f, 0.42f * (1 - bounce * 2));   // or it seems to float where it comes to rest
                    float roll = d / 0.45f * Mathf.Rad2Deg;
                    _herd.Thing(Beast.Barrel, at + Vector3.up * (0.43f + bounce), Quaternion.Euler(0, yaw, 0) * Quaternion.Euler(roll, 0, 0), 1f, Color.white);
                    if (t > r.end) Rolled.Add(new Fallen { at = at + Vector3.up * 0.43f, turn = Quaternion.Euler(0, yaw, 0), spin = roll });
                    continue;
                }
                var kind = r.kind == RunnerKind.Goat ? Beast.Goat : r.kind == RunnerKind.Pig ? Beast.Pig : Beast.Sheep;
                float go = ran, stride = 1f, graze = 0, back = 0;
                if (r.done && t > r.end)
                {
                    // they look about, find something to eat, and in the end wander home the way they came
                    // (all the sooner where the gate is needed again soon)
                    float hurry = w.GoatsHurry;
                    double after = t - r.end, rest = (35 + (r.id % 5) * 8) * SimTime.Minute * hurry;
                    if (after < rest) { stride = 0; graze = after > 240 ? 1 : 0; back = after > 100 ? r.id * 77 % 360 : 0; }   // (led by a finger, it only waits for a blink)
                    else { go = len - (float)(after - rest) * GoHome / hurry; stride = 0.45f; back = 180; if (go <= 0) continue; }
                }
                if (kind == Beast.Goat) goats++; else if (kind == Beast.Pig) pigs++; else sheep++;
                var pos = Spot(r, go, out float face);
                // at the far end they spread out a little instead of standing inside one another
                float near = r.done ? Mathf.Clamp01((go - (len - 5f)) / 5f) * Mathf.Clamp01((float)((t - r.end) / 240)) : 0; near *= near;
                float ang = r.id * 2.4f;
                pos = TerrainBuilder.Ground(pos.x + Mathf.Cos(ang) * 2.1f * near, pos.z + Mathf.Sin(ang) * 2.1f * near);
                // led by a finger, they change their minds twice a second: they turn, they don't snap round
                if (_faces.TryGetValue(r.id, out float was)) face = Mathf.MoveTowardsAngle(was, face, 560f * step);
                _faces[r.id] = face;
                _herd.Walk(kind, pos, face + back, go / (Herd.Stride(kind) * (stride > 0.6f ? 2.3f : 1.1f)) * Mathf.PI * 2 + r.id, stride, graze, Time.time * 3f + r.id, 1.12f, Herd.Coat(kind, r.id));
            }
            _herd.Away(Beast.Goat, goats + GoatsLed); _herd.Away(Beast.Pig, pigs); _herd.Away(Beast.Sheep, sheep);
        }

        /// <summary>Is something tearing about right now, and where?</summary>
        public bool Bolting(World w, double t, out Vector3 at)
        {
            foreach (var r in w.Runners)
            {
                if (t < r.start || t > r.end) continue;
                at = TerrainBuilder.Ground(w.RunnerPosition(r, t));
                if (at.x * at.x + at.z * at.z < 200) return true;
            }
            at = default;
            return false;
        }

        static Vector3 Spot(Runner r, float d, out float yaw)
        {
            var a = NavGraph.Sample(r.path, Mathf.Max(0, d - 0.5f)); var b = NavGraph.Sample(r.path, Mathf.Min(r.length, d + 0.5f));
            yaw = Mathf.Atan2(b.x - a.x, b.z - a.z) * Mathf.Rad2Deg;
            return TerrainBuilder.Ground(NavGraph.Sample(r.path, d));
        }

        // ------------------------------------------------------------------ patches of oddness

        /// <summary>A miracle that a finger is leading about: whose act it is, and where the finger has it.</summary>
        public (int act, Vector3 at)? Called;
        /// <summary>A star hangs over this spot, and waits to be let go.</summary>
        public Vector3? Hanging;
        Vector3 _hung; float _hungAt = -9; (int id, Vector3 from) _fell = (-1, default);

        struct Drop { public double born; public float x, z; public int key; public bool wet; }

        /// <summary>What comes down out of a miracle that is being led about, one by one: each where the miracle was at that moment.</summary>
        sealed class Rain
        {
            public int id, count; public double seen, moved; public Vec2 last; public Vector3 centre, way; public float due; public bool late;
            public readonly List<Drop> drops = new List<Drop>();
        }
        readonly List<Rain> _rains = new List<Rain>();
        const float FallsFor = World.FrogsFall / 120f;

        /// <summary>
        /// Where it is right now, as it is drawn: under the finger while that has it, and in a replay gliding from one place it
        /// was led to to the next.
        /// </summary>
        Rain Follow(World w, Happening h, double t)
        {
            Rain r = null;
            foreach (var x in _rains) if (x.id == h.id) r = x;
            if (r == null || t < r.seen - 1)          // seen for the first time, or time has gone back
            {
                if (r != null) _rains.Remove(r);
                if (_rains.Count > 3) _rains.RemoveAt(0);
                r = new Rain { id = h.id, seen = t, moved = h.start, last = h.pos, centre = TerrainBuilder.Ground(h.pos), late = t - h.start > 120 };
                _rains.Add(r);
            }
            float dt = Mathf.Min(0.4f, (float)((t - r.seen) / 120.0));
            r.seen = t;
            bool held = Called.HasValue && w.ComesFrom(h.causeEventId, Called.Value.act);
            if (held || h.pos.x != r.last.x || h.pos.z != r.last.z) { r.last = h.pos; r.moved = t; }
            var was = r.centre;
            r.centre = Vector3.Lerp(was, held ? Called.Value.at : TerrainBuilder.Ground(h.pos), 1 - Mathf.Exp(-dt * (held ? 22 : 6)));
            if (dt < 1e-5f) return r;
            r.way = Vector3.Lerp(r.way, Vector3.ClampMagnitude((r.centre - was) / dt, 13), 1 - Mathf.Exp(-dt * 8));
            bool frogs = h.kind == HappeningKind.Frogs;
            if (h.kind == HappeningKind.Dance || r.late || (t - h.start > (frogs ? 3.4 : 4.0) * 120 && t - r.moved > 0.8 * 120)) return r;
            // each comes down a little ahead of where it is now: that is where it will be by then
            for (r.due += dt * (frogs ? 12.5f : 25f); r.due >= 1; r.due--)
            {
                int key = h.id * 97 + r.count++;
                float a = Hash(key, 1) * Mathf.PI * 2, far = Mathf.Sqrt(Hash(key, 2)) * h.radius * 0.95f;
                var at = r.centre + r.way * (FallsFor * 0.8f);
                float x = at.x + Mathf.Cos(a) * far, z = at.z + Mathf.Sin(a) * far;
                r.drops.Add(new Drop { born = t, key = key, x = x, z = z, wet = Roller.IsWater(x, z) });
            }
            return r;
        }

        void Falling(Rain r, bool frogs, double t, float left)
        {
            for (int i = r.drops.Count - 1; i >= 0; i--)
            {
                var d = r.drops[i];
                float life = (float)((t - d.born) / 120.0);
                if (d.wet && life >= FallsFor) { r.drops.RemoveAt(i); continue; }
                if (frogs)
                {
                    // one after another they hop off into the grass
                    float stays = 11f + Hash(d.key, 9) * 34f - life;
                    if (stays <= 0) { r.drops.RemoveAt(i); continue; }
                    Frog(d.key, life, FallsFor, d.x, d.z, 2.0f * Mathf.Clamp01(Mathf.Min(stays, left * 0.8f - Hash(d.key, 4) * 1.5f)));
                    continue;
                }
                float over = life - 2.1f - Hash(d.key, 4) * 3.2f;
                if (over > 0.3f) { r.drops.RemoveAt(i); continue; }
                Coin(d.key, life, 0.7f, over, d.x, d.z);
            }
        }

        void Patches(World w, double t)
        {
            float glow = 0;
            if (Hanging.HasValue)
            {
                float now = Time.unscaledTime;
                var over = Hanging.Value + Vector3.up * (12f + Mathf.Sin(now * 2.3f) * 0.35f);
                _hung = now - _hungAt > 0.5f ? over + Vector3.up * 14f : Vector3.Lerp(_hung, over, 1 - Mathf.Exp(-Time.unscaledDeltaTime * 9));
                _hungAt = now;
                _trail.transform.position = _hung; if (Random.value < 0.6f) _trail.Emit(1);
                CitizenView.Sprites?.Picture(_hung, 3.6f + 0.3f * Mathf.Sin(now * 5f), Feeling.Star, 1, CitizenView.CameraFacing, now * 90f);
                _light.transform.position = Vector3.Lerp(_hung, Hanging.Value, 0.45f); glow = 5f + Mathf.Sin(now * 5f);
            }
            foreach (var h in w.Happenings)
            {
                if (t < h.start || t >= h.until) continue;
                // in seconds at the ordinary speed
                float age = (float)((t - h.start) / 120.0), left = (float)((h.until - t) / 120.0);
                var led = World.IsLed(h) ? Follow(w, h, t) : null;
                switch (h.kind)
                {
                    case HappeningKind.Frogs: if (led != null && !led.late) Falling(led, true, t, left); else Frogs(h, age, left); break;
                    case HappeningKind.Coins: if (led != null && !led.late) Falling(led, false, t, left); else Coins(h, age, left); break;
                    case HappeningKind.Bees: Swarm(TerrainBuilder.Ground(h.pos) + Vector3.up * 1.3f, 11, 1.5f + Mathf.Min(1.4f, age), 0.36f, Mathf.Clamp01(left)); break;
                    case HappeningKind.Dance:
                        var mid = led != null ? led.centre : TerrainBuilder.Ground(h.pos);
                        for (int i = 0; i < 16; i++)
                        {
                            float k = Mathf.Repeat(age * 0.32f + Hash(i, 1), 1f), a = Hash(i, 2) * 6.283f, r = Mathf.Sqrt(Hash(i, 3)) * h.radius * 0.75f;
                            var at = TerrainBuilder.Ground(mid.x + Mathf.Cos(a) * r, mid.z + Mathf.Sin(a) * r) + Vector3.up * (1.6f + k * 4.2f) + Vector3.right * Mathf.Sin(age * 2f + i) * 0.4f;
                            CitizenView.Sprites?.Picture(at, 1.15f, Feeling.Note, Mathf.Sin(k * Mathf.PI) * Mathf.Clamp01(left * 0.7f), CitizenView.CameraFacing, Mathf.Sin(age * 3f + i) * 18f);
                        }
                        break;
                    case HappeningKind.Star:
                    {
                        if (_fell.id != h.id && age < 0.4f && Time.unscaledTime - _hungAt < 0.6f) _fell = (h.id, _hung);
                        bool hung = _fell.id == h.id;
                        float fall = hung ? 0.75f : 2.1f;
                        var ground = TerrainBuilder.Ground(h.pos);
                        if (age < fall)
                        {
                            float k = age / fall;
                            var at = Vector3.Lerp(hung ? _fell.from : ground + new Vector3(-62f, 88f, -26f), ground + Vector3.up * 0.6f, k * k * (1.6f - 0.6f * k));
                            _trail.transform.position = at; _trail.Emit(4);
                            CitizenView.Sprites?.Picture(at, 4.2f - 1.4f * k, Feeling.Star, 1, CitizenView.CameraFacing, age * 420f);
                            _light.transform.position = at; glow = 6f + 8f * k;
                        }
                        else
                        {
                            if (_landed.Add(h.id) && age < fall + 0.5f)
                            {
                                RippleFx.Spawn(ground, Palette.Fate * 1.3f, 20); RippleFx.Spawn(ground, new Color(0.6f, 1.2f, 1.9f), 13); RippleFx.Spawn(ground, Palette.Fate, 7);
                                Confetti(ground + Vector3.up, 60);
                            }
                            _trail.transform.position = ground + Vector3.up * 0.7f; if (Random.value < 0.25f) _trail.Emit(1);
                            CitizenView.Sprites?.Picture(ground + Vector3.up * (0.95f + Mathf.Sin(age * 2.2f) * 0.12f), 1.5f, Feeling.Star, Mathf.Clamp01(left), CitizenView.CameraFacing, Mathf.Sin(age * 1.3f) * 12f);
                            _light.transform.position = ground + Vector3.up * 1.4f; glow = 4f * Mathf.Clamp01(left);
                        }
                        break;
                    }
                }
            }
            _light.intensity = glow;
        }

        void Frogs(Happening h, float age, float left)
        {
            for (int i = 0; i < 34; i++)
            {
                int key = h.id * 97 + i;
                float life = age - Hash(key, 3) * 3.6f;
                if (life < 0) continue;
                float a = Hash(key, 1) * Mathf.PI * 2, r = Mathf.Sqrt(Hash(key, 2)) * h.radius * 0.95f;
                Frog(key, life, 1f, h.pos.x + Mathf.Cos(a) * r, h.pos.z + Mathf.Sin(a) * r, 2.0f * Mathf.Clamp01(left * 0.8f - Hash(key, 4) * 1.5f));
            }
        }

        /// <summary>One frog: it falls for so long, and then it hops about where it has come down.</summary>
        void Frog(int key, float life, float fall, float bx, float bz, float size)
        {
            if (size <= 0.01f) return;
            var tint = Color.Lerp(Color.white, new Color(0.75f, 0.85f, 0.40f), Hash(key, 5));
            if (life < fall)
            {
                float k = life / fall;
                _herd.Thing(Beast.Frog, TerrainBuilder.Ground(bx, bz) + Vector3.up * ((1 - k * k) * 26f * fall), Quaternion.Euler(k * 520f, Hash(key, 1) * 360f, k * 260f), size, tint, false);
                return;
            }
            life -= fall;
            float period = 1.0f + Hash(key, 6) * 1.7f;
            int hop = Mathf.FloorToInt(life / period);
            float u = Mathf.Clamp01((life / period - hop) * period / 0.42f);
            Vector2 At(int n) => new Vector2(bx + (Hash(key * 13 + n, 7) - 0.5f) * 3.0f, bz + (Hash(key * 13 + n, 8) - 0.5f) * 3.0f);
            var from = hop == 0 ? new Vector2(bx, bz) : At(hop); var to = At(hop + 1);
            var p = Vector2.Lerp(from, to, u);
            float up = 4 * u * (1 - u), squash = u >= 1 || u <= 0 ? 1 - 0.18f * Mathf.Max(0, 1 - (life - hop * period - 0.42f) * 7f) * (u >= 1 ? 1 : 0) : 1.12f;
            var g = TerrainBuilder.Ground(p.x, p.y);
            float yaw = Mathf.Atan2(to.x - from.x, to.y - from.y) * Mathf.Rad2Deg;
            _herd.Thing(Beast.Frog, g + Vector3.up * (up * 0.75f), Quaternion.Euler(-26f * (1 - 2 * u) * (up > 0.01f ? 1 : 0), yaw, 0), size * (0.9f + 0.1f * squash), tint);
            CitizenView.Sprites?.Shadow(g, 0.18f * size * (1 - up * 0.4f), 0.35f);
        }

        void Coins(Happening h, float age, float left)
        {
            for (int i = 0; i < 64; i++)
            {
                int key = h.id * 61 + i;
                float life = age - Hash(key, 3) * 4.2f;
                float gone = 3.4f + Hash(key, 4) * 9f;
                if (life < 0 || age > gone + 0.3f) continue;
                float a = Hash(key, 1) * Mathf.PI * 2, r = Mathf.Sqrt(Hash(key, 2)) * h.radius * 0.95f;
                Coin(i, life, 0.95f, age - gone, h.pos.x + Mathf.Cos(a) * r, h.pos.z + Mathf.Sin(a) * r);
            }
        }

        /// <param name="over">For how long somebody has had it in their hand.</param>
        void Coin(int i, float life, float fall, float over, float x, float z)
        {
            var g = TerrainBuilder.Ground(x, z);
            float y = 0.05f, spin = 0;
            if (life < fall) { float k = life / fall; y = (1 - k * k) * 23f * fall; spin = 1; }
            else if (life < fall + 0.5f) { float k = (life - fall) / 0.5f; y = 0.05f + 4 * k * (1 - k) * 0.7f; spin = 1 - k; }
            if (over > 0) y += over * 5f;   // snatched up
            _herd.Thing(Beast.Coin, g + Vector3.up * y, Quaternion.Euler(spin * (life * 700f + i % 360 * 40f), i % 360 * 53f, spin * 50f), 1.5f, new Color(1.25f, 1.2f, 1.05f), spin > 0);
        }
    }
}
