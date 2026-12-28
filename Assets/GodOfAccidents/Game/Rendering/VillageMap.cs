using System.Collections.Generic;
using GOA.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace GOA.Game
{
    /// <summary>
    /// One small picture of the village from above that the ground, the houses, the people and the animals all look things up
    /// in: where lamplight falls at night, how dark it is at the foot of a wall and where the lanes are worn bare. One look
    /// into one texture does the work of two dozen lights. It also knows where no grass can grow, and puts up the street lamps,
    /// more of them as the village grows.
    /// </summary>
    public sealed class VillageMap
    {
        public const float Half = 100f;                                  // metres either side of the middle
        static readonly Vector2 Middle = new Vector2(0, -14);
        const int Size = 512;
        const float Texel = Half * 2 / Size;
        /// <summary>Lanes are kept as a distance, so their edges stay sharp however coarse the picture is.</summary>
        const float LaneReach = 4f;

        // how strong the lamps burn at night, and the colours of what is underfoot (static fields: they are tuned while the game runs)
        public static float LampPower = 1.7f;
        public static Color Earth = new Color(0.46f, 0.31f, 0.185f), EarthDark = new Color(0.33f, 0.215f, 0.13f);
        public static Color Soil = new Color(0.30f, 0.185f, 0.115f), Paving = new Color(0.47f, 0.43f, 0.37f);

        static readonly int IdMap = Shader.PropertyToID("_GOA_Village"), IdArea = Shader.PropertyToID("_GOA_VillageArea"), IdPloughed = Shader.PropertyToID("_GOA_Ploughed"),
            IdEarth = Shader.PropertyToID("_GOA_Earth"), IdEarthDark = Shader.PropertyToID("_GOA_EarthDark"), IdSoil = Shader.PropertyToID("_GOA_Soil"), IdPaving = Shader.PropertyToID("_GOA_Paving");

        /// <summary>Lamps beside the lanes: where, which way the arm points (degrees), and from which age on. Clear of doors, barrels and goats.</summary>
        static readonly (float x, float z, float turn, Era from)[] Spots =
        {
            (-5.6f, 3.4f, 150, Era.Hamlet), (4.9f, -5.6f, 330, Era.Hamlet), (-2.6f, 15.6f, 150, Era.Hamlet), (22.6f, -4.9f, 340, Era.Hamlet), (-4.2f, -13.6f, 45, Era.Hamlet), (-14.6f, 2.3f, 180, Era.Hamlet),
            (29.6f, 4.9f, 250, Era.Village), (11.5f, 12.4f, 0, Era.Village), (30.6f, 14.6f, 300, Era.Village), (-22.6f, 18f, 290, Era.Village), (16.9f, -27.4f, 60, Era.Village), (-18.2f, -31.8f, 300, Era.Village),
            (44.6f, 2.6f, 180, Era.Town), (71.6f, 2.6f, 180, Era.Town), (2.8f, 33.5f, 270, Era.Town),
        };

        readonly Texture2D _map;
        readonly byte[] _px = new byte[Size * Size * 4];
        readonly GameObject _posts;
        readonly MeshFilter _mesh;
        string _key = "";
        float _look;

        public VillageMap(Transform parent)
        {
            _map = new Texture2D(Size, Size, TextureFormat.RGBA32, true, true) { name = "VillageMap", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            _posts = new GameObject("StreetLamps");
            _posts.transform.SetParent(parent, false);
            _mesh = _posts.AddComponent<MeshFilter>();
            _posts.AddComponent<MeshRenderer>().sharedMaterials = new[] { Mats.Stylized("props", rim: 0.3f), Mats.Emissive("windows", Palette.WindowGlow * 2.6f, 1f) };
            Shader.SetGlobalTexture(IdMap, _map);
        }

        /// <summary>Another world is on the table: have a look at it right away.</summary>
        public void Soon() => _look = 0;
        public void Again() { _look = 0; _key = ""; }

        /// <summary>How much of a spot the picture covers: 1 in the middle, 0 from its edge outwards.</summary>
        public static float Cover(float x, float z) => Mathf.Clamp01((Half - Mathf.Max(Mathf.Abs(x - Middle.x), Mathf.Abs(z - Middle.y))) / 6f);

        public void Tick(World w, double t, float night)
        {
            if (Time.unscaledTime >= _look)
            {
                _look = Time.unscaledTime + 0.7f;
                var sb = new System.Text.StringBuilder();
                sb.Append((int)w.Era).Append('/').Append(w.Nav.nodes.Count).Append('/').Append(w.Seed);
                foreach (var b in w.Buildings) sb.Append(b.destroyed ? 'x' : b.Complete ? 'c' : b.buildProgress > 0 ? 'b' : '.');
                var key = sb.ToString();
                if (key != _key) { _key = key; Draw(w); }
            }
            // flames are never quite still
            float flicker = 1 + 0.03f * Mathf.Sin(Time.time * 7.3f) + 0.02f * Mathf.Sin(Time.time * 12.1f);
            Shader.SetGlobalVector(IdArea, new Vector4(Middle.x - Half, Middle.y - Half, 1f / (Half * 2), LampPower * Mathf.SmoothStep(0, 1, night * 1.2f) * flicker));
            // the first furrow is cut on the first day of winter, the last one just before it ends
            float ploughed = SimTime.SeasonOf((long)t) == Season.Winter ? Mathf.Clamp01(0.12f + (float)(SimTime.DayOfSeason((long)t) - 1 + SimTime.HourOfDay(t) / 24.0) / 5.5f) : 1f;
            Shader.SetGlobalFloat(IdPloughed, ploughed);
            Shader.SetGlobalColor(IdEarth, Earth); Shader.SetGlobalColor(IdEarthDark, EarthDark); Shader.SetGlobalColor(IdSoil, Soil); Shader.SetGlobalColor(IdPaving, Paving);
        }

        // ------------------------------------------------------------------ drawing it

        delegate float Shape(float x, float z);

        void Stamp(int channel, float x0, float z0, float x1, float z1, Shape shape, bool add = false)
        {
            int ax = Mathf.Clamp(Mathf.FloorToInt((x0 - Middle.x + Half) / Texel), 0, Size - 1), bx = Mathf.Clamp(Mathf.CeilToInt((x1 - Middle.x + Half) / Texel), 0, Size - 1);
            int az = Mathf.Clamp(Mathf.FloorToInt((z0 - Middle.y + Half) / Texel), 0, Size - 1), bz = Mathf.Clamp(Mathf.CeilToInt((z1 - Middle.y + Half) / Texel), 0, Size - 1);
            for (int j = az; j <= bz; j++)
                for (int i = ax; i <= bx; i++)
                {
                    float v = shape((i + 0.5f) * Texel - Half + Middle.x, (j + 0.5f) * Texel - Half + Middle.y);
                    if (v <= 0) continue;
                    int k = (j * Size + i) * 4 + channel;
                    int old = _px[k], now = (int)(v * 255f + 0.5f);
                    _px[k] = (byte)Mathf.Min(255, add ? old + now : Mathf.Max(old, now));
                }
        }

        /// <summary>Metres to a house's walls; less than nothing inside.</summary>
        static float ToWalls(Building b, float x, float z)
        {
            float cs = Mathf.Cos(-b.rotation), sn = Mathf.Sin(-b.rotation), dx = x - b.pos.x, dz = z - b.pos.z;
            float lx = Mathf.Abs(dx * cs - dz * sn) - b.size.x * 0.5f, lz = Mathf.Abs(dx * sn + dz * cs) - b.size.z * 0.5f;
            float ox = Mathf.Max(lx, 0), oz = Mathf.Max(lz, 0);
            return Mathf.Sqrt(ox * ox + oz * oz) + Mathf.Min(Mathf.Max(lx, lz), 0);
        }

        static float Pool(float x, float z, float cx, float cz, float r)
        {
            float d = ((x - cx) * (x - cx) + (z - cz) * (z - cz)) / (r * r);
            return d >= 1 ? 0 : (1 - d) * (1 - d);
        }

        static bool HasHearth(BuildingType t) => t != BuildingType.Well && t != BuildingType.Barn && t != BuildingType.Granary && t != BuildingType.Haystack && t != BuildingType.Market && t != BuildingType.ClockTower && t != BuildingType.Mill;

        void Draw(World w)
        {
            System.Array.Clear(_px, 0, _px.Length);
            foreach (var n in w.Nav.nodes)
                foreach (var l in n.links)
                {
                    if (l <= n.id) continue;
                    var a = n.pos; var b = w.Nav.Node(l).pos;
                    Stamp(2, Mathf.Min(a.x, b.x) - LaneReach, Mathf.Min(a.z, b.z) - LaneReach, Mathf.Max(a.x, b.x) + LaneReach, Mathf.Max(a.z, b.z) + LaneReach,
                        (x, z) => 1 - Vec2.DistanceToSegment(new Vec2(x, z), a, b, out _) / LaneReach);
                }
            foreach (var b in w.Buildings)
            {
                if (b.destroyed || b.buildProgress <= 0) continue;
                float reach = Mathf.Max(b.size.x, b.size.z) * 0.75f + 3f;
                const float Shade = 1.7f, Spill = 2.8f;
                bool low = b.type == BuildingType.Market || b.type == BuildingType.Well || b.type == BuildingType.Haystack;
                Stamp(1, b.pos.x - reach, b.pos.z - reach, b.pos.x + reach, b.pos.z + reach, (x, z) => { float d = 1 - Mathf.Max(0, ToWalls(b, x, z)) / Shade; return d <= 0 ? 0 : d * d * (low ? 0.55f : 1f); });
                Stamp(3, b.pos.x - reach, b.pos.z - reach, b.pos.x + reach, b.pos.z + reach, (x, z) => Mathf.Clamp01(1 - ToWalls(b, x, z) / 0.35f));
                if (!b.Complete || !HasHearth(b.type)) continue;
                Stamp(0, b.pos.x - reach, b.pos.z - reach, b.pos.x + reach, b.pos.z + reach, (x, z) => { float d = 1 - Mathf.Max(0, ToWalls(b, x, z)) / Spill; return d <= 0 ? 0 : d * d * 0.22f; }, true);
                if (b.nodeId < 0) continue;
                var door = w.Nav.Node(b.nodeId).pos;
                float r = b.type == BuildingType.Tavern ? 7.5f : 4.6f, how = b.type == BuildingType.Tavern ? 0.8f : 0.5f;
                Stamp(0, door.x - r, door.z - r, door.x + r, door.z + r, (x, z) => Pool(x, z, door.x, door.z, r) * how, true);
            }
            foreach (var toy in VillageLayout.Toys) { var p = toy.pos; Stamp(3, p.x - 2, p.z - 2, p.x + 2, p.z + 2, (x, z) => Mathf.Clamp01(2f - Vec2.Distance(new Vec2(x, z), p) / 0.9f)); }
            var kit = new MeshKit();
            foreach (var s in Spots)
            {
                if (w.Era < s.from) continue;
                bool room = true;
                foreach (var b in w.Buildings) if (!(b.destroyed && b.buildProgress <= 0) && b.buildProgress > 0 && ToWalls(b, s.x, s.z) < 0.7f) { room = false; break; }
                if (!room) continue;
                var arm = Quaternion.Euler(0, s.turn, 0) * Vector3.forward * 0.62f;
                float lx = s.x + arm.x, lz = s.z + arm.z;
                Stamp(0, lx - 9, lz - 9, lx + 9, lz + 9, (x, z) => Pool(x, z, lx, lz, 9f) * 0.85f, true);
                Post(kit, TerrainBuilder.Ground(s.x, s.z), s.turn);
            }
            if (_mesh.sharedMesh) Object.Destroy(_mesh.sharedMesh);
            _mesh.sharedMesh = kit.ToMesh("StreetLamps");
            // nothing may smear past the edge
            for (int i = 0; i < Size; i++) for (int c = 0; c < 4; c++) { _px[i * 4 + c] = 0; _px[((Size - 1) * Size + i) * 4 + c] = 0; _px[i * Size * 4 + c] = 0; _px[(i * Size + Size - 1) * 4 + c] = 0; }
            _map.SetPixelData(_px, 0);
            _map.Apply(true);
        }

        /// <summary>A wooden post with an arm, and a lantern hanging from it.</summary>
        static void Post(MeshKit k, Vector3 at, float turn)
        {
            var wood = Palette.Timber * 1.15f;
            k.Sub(0);
            k.M = Matrix4x4.TRS(at, Quaternion.Euler(0, turn, 0), Vector3.one);
            k.Box(new Vector3(0, 1.35f, 0), new Vector3(0.14f, 2.75f, 0.14f), wood);
            k.Box(new Vector3(0, 0.09f, 0), new Vector3(0.3f, 0.18f, 0.3f), Palette.Stone);
            k.Pyramid(new Vector3(0, 2.72f, 0), 0.2f, 0.12f, wood * 0.85f);
            k.Box(new Vector3(0, 2.58f, 0.34f), new Vector3(0.09f, 0.09f, 0.78f), wood);
            k.M = Matrix4x4.TRS(at, Quaternion.Euler(0, turn, 0), Vector3.one) * Matrix4x4.TRS(new Vector3(0, 2.36f, 0.24f), Quaternion.Euler(-45, 0, 0), Vector3.one);
            k.Box(Vector3.zero, new Vector3(0.07f, 0.07f, 0.55f), wood);
            k.M = Matrix4x4.TRS(at, Quaternion.Euler(0, turn, 0), Vector3.one);
            k.Box(new Vector3(0, 2.47f, 0.62f), new Vector3(0.03f, 0.16f, 0.03f), Palette.Iron);
            k.Pyramid(new Vector3(0, 2.29f, 0.62f), 0.36f, 0.15f, Palette.Iron);
            k.Box(new Vector3(0, 1.93f, 0.62f), new Vector3(0.3f, 0.05f, 0.3f), Palette.Iron);
            for (int x = -1; x <= 1; x += 2) for (int z = -1; z <= 1; z += 2) k.Box(new Vector3(x * 0.125f, 2.11f, 0.62f + z * 0.125f), new Vector3(0.035f, 0.34f, 0.035f), Palette.Iron);
            k.Sub(1);
            k.Box(new Vector3(0, 2.11f, 0.62f), new Vector3(0.21f, 0.3f, 0.21f), Palette.WindowGlow);
            k.Sub(0);
            k.M = Matrix4x4.identity;
        }
    }
}
