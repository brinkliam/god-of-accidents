using System;
using System.Collections.Generic;
using GOA.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace GOA.Game
{
    public enum PickKind { None, Citizen, Prop, Building, Ground }

    public struct PickResult
    {
        public PickKind kind; public int id; public Vector3 point; public float screenDistance;
    }

    /// <summary>Presents a World as a living miniature: buildings, villagers, animals, toys, props, fires, birds and crops.</summary>
    public sealed class WorldView : MonoBehaviour
    {
        public World World { get; private set; }
        public Foliage Foliage { get; private set; }
        public Atmosphere Atmosphere;
        Transform _static, _dynamic;
        readonly Dictionary<int, CitizenView> _citizens = new Dictionary<int, CitizenView>();
        readonly List<BuildingView> _buildings = new List<BuildingView>();
        readonly Dictionary<int, PropView> _props = new Dictionary<int, PropView>();
        readonly Dictionary<int, FireView> _fires = new Dictionary<int, FireView>();
        readonly List<(Glimmer g, ParticleSystem ps, Light l)> _glimmers = new List<(Glimmer, ParticleSystem, Light)>();
        Transform _crow;
        Transform _crowWingL, _crowWingR;
        readonly Dictionary<int, ToyView> _toys = new Dictionary<int, ToyView>();
        readonly Dictionary<int, int> _reach = new Dictionary<int, int>();
        float _reachTimer;
        Crowd _crowd; Sprites _sprites; Herd _herd; Mayhem _mayhem; Pigeons _pigeons;
        readonly List<Vector2> _feet = new List<Vector2>();   // where everybody in sight stands, for the pigeons
        /// <summary>The flock on the square goes up.</summary>
        public Action<Vector3> OnFlutter;
        /// <summary>Everybody who can be seen, as they are drawn right now.</summary>
        public readonly List<CitizenView> InSight = new List<CitizenView>();
        /// <summary>A pebble, trinket, lantern or cart that the player has got hold of, or has just thrown (null: it lies where the village says).</summary>
        public Func<int, Body> Loose = _ => null;
        /// <summary>Draws the rest of what is loose: it needs the herd between its Begin and its Draw.</summary>
        public Action<Herd, Mayhem, float> DrawLoose;
        /// <summary>The player's own hand does the work: no rings to tap on.</summary>
        public bool ByHand;
        /// <summary>The light that somebody follows, while the finger has it: whose it is, and where.</summary>
        public (int citizen, Vector3 at)? LightHeld;
        /// <summary>The player is holding the crow over this spot, with what it carries.</summary>
        public Vector3? CrowOver;
        /// <summary>Where a bedsheet comes from that the player has thrown over somebody.</summary>
        public Vector3? SheetFrom;
        float _simSpeed;
        readonly List<Transform> _flock = new List<Transform>();
        ParticleSystem _gustFx;
        ParticleSystem _dust, _sparkles, _splash;
        ParticleSystem _waterfallMist;
        Material _cropMat;
        VillageMap _map;
        Transform _selection;
        Material _selectionMat;
        public PickResult Selected;
        public float Quality = 1f;
        float _ripplePhase;
        // opportunity markers: flashing rings where a nudge would cause something juicy right now
        public bool ShowOpportunities;
        public readonly List<Opportunity> Opportunities = new List<Opportunity>();
        readonly List<(Transform t, Material m)> _oppMarkers = new List<(Transform, Material)>();
        float _oppTimer;
        // armed power: valid targets glow, invalid ones are dimmed
        public PowerType? Armed;
        readonly List<(Transform t, Material m)> _targetRings = new List<(Transform, Material)>();

        static float RoofHeight(Building b) => b.type switch
        {
            BuildingType.Chapel => 15f, BuildingType.ClockTower => 21f, BuildingType.Windmill => 17f, BuildingType.Mill => 11f,
            BuildingType.ElderHall => 10f, BuildingType.Library => 10f, BuildingType.Well => 3.5f, BuildingType.Haystack => 4.5f,
            BuildingType.Wall => 4f, BuildingType.House => 7f + b.tier * 1.8f, BuildingType.Tavern => 12f, BuildingType.Barn => 10f,
            BuildingType.Granary => 10f, BuildingType.Workshop => 9f, BuildingType.Market => 7f, _ => 9f,
        };

        /// <summary>Lowest camera height over this point: clear of every roof, with a little headroom.</summary>
        public float CameraFloor(Vector3 p)
        {
            float floor = float.MinValue;
            if (World == null) return floor;
            var hp = new Vec2(p.x, p.z);
            foreach (var b in World.Buildings)
            {
                if (b.destroyed && b.buildProgress <= 0) continue;
                var local = hp - b.pos;
                float cs = Mathf.Cos(-b.rotation), sn = Mathf.Sin(-b.rotation);
                float lx = Mathf.Abs(local.x * cs - local.z * sn) - b.size.x * 0.5f, lz = Mathf.Abs(local.x * sn + local.z * cs) - b.size.z * 0.5f;
                float outside = Mathf.Max(lx, lz);
                if (outside > 6f) continue;
                // full clearance over the roof, tapering to nothing three metres beyond the walls
                float h = TerrainBuilder.Height(b.pos.x, b.pos.z) + RoofHeight(b) * (b.Complete ? 1 : Mathf.Max(0.3f, b.buildProgress)) + 2.5f;
                // full clearance within a metre of the walls (meshes overhang their footprints), tapering out to six metres
                floor = Mathf.Max(floor, Mathf.Lerp(h, h - 8f, Mathf.Clamp01((outside - 1f) / 5f)));
            }
            return floor;
        }

        /// <summary>The top of the house that stands here, or the lowest number there is where none does.</summary>
        public float RoofAt(Vector3 p)
        {
            float top = float.MinValue;
            if (World == null) return top;
            var hp = new Vec2(p.x, p.z);
            foreach (var b in World.Buildings)
            {
                if (b.destroyed && b.buildProgress <= 0) continue;
                var local = hp - b.pos;
                float reach = Mathf.Max(b.size.x, b.size.z);
                if (Mathf.Abs(local.x) > reach || Mathf.Abs(local.z) > reach) continue;
                float cs = Mathf.Cos(-b.rotation), sn = Mathf.Sin(-b.rotation);
                float lx = Mathf.Abs(local.x * cs - local.z * sn) - b.size.x * 0.5f, lz = Mathf.Abs(local.x * sn + local.z * cs) - b.size.z * 0.5f;
                if (Mathf.Max(lx, lz) > 0.7f) continue;
                top = Mathf.Max(top, TerrainBuilder.Height(b.pos.x, b.pos.z) + RoofHeight(b) * (b.Complete ? 1 : Mathf.Max(0.3f, b.buildProgress)));
            }
            return top;
        }

        /// <summary>How high whatever is built here really is, as it is drawn: roof, porch, awning, chimney (the lowest number there is where nothing is).</summary>
        public float Top(Vector3 p)
        {
            float top = float.MinValue;
            foreach (var b in _buildings) top = Mathf.Max(top, b.Top(p.x, p.z));
            return top;
        }

        /// <summary>
        /// Where a look from the camera meets a house on its way to the ground, and how high that house is there. Less than
        /// that high: it is a wall, or the edge of a roof, that one sees.
        /// </summary>
        public bool MeetsHouse(Ray look, Vector3 ground, out Vector3 at, out float top)
        {
            at = ground; top = float.MinValue;
            float steep = -look.direction.y;
            if (steep < 0.05f) return false;
            // (nothing in the village is higher than this, and the rest of the way there is only air)
            float end = Vector3.Distance(look.origin, ground);
            for (float d = Mathf.Max(0, end - 22f / steep); d < end; d += 0.25f)
            {
                var p = look.GetPoint(d);
                float high = Top(p);
                if (p.y > high) continue;
                at = p; top = high;
                return true;
            }
            return false;
        }

        /// <summary>The valley itself. Who lives in it comes with the first <see cref="Bind"/>.</summary>
        public void Init(World w, float quality)
        {
            Quality = quality;
            _static = new GameObject("Static").transform; _static.SetParent(transform, false);
            var terrainMat = Mats.Stylized("terrain", foliage: 1f, rim: 0.03f, wrap: 0.3f, uvMask: true, detail: 3);
            TerrainBuilder.Build(w, _static, terrainMat, quality >= 0.75f ? 1f : 0.7f);
            Bootstrap.Mark("ground");
            WaterBuilder.Build(_static);
            Foliage = new Foliage();
            Foliage.Build(w, quality);
            Bootstrap.Mark("river and trees");
            BuildFences(w);
            _map = new VillageMap(_static);
            BuildCrops(w);
            Bootstrap.Mark("fields");
            BuildAnimals();
            _waterfallMist = Fx.Make(_static, "WaterfallMist", Fx.MistCfg, TerrainBuilder.Ground(VillageLayout.RiverX(TerrainBuilder.WaterfallZ - 4), TerrainBuilder.WaterfallZ - 4) + Vector3.up);
            _dust = Fx.Make(transform, "Dust", Fx.DustCfg); Fx.SetRate(_dust, 0);
            var stepCfg = Fx.DustCfg; stepCfg.size0 = 0.25f; stepCfg.size1 = 0.5f; stepCfg.life0 = 0.5f; stepCfg.life1 = 0.9f; stepCfg.speed0 = 0.2f; stepCfg.speed1 = 0.6f; stepCfg.radius = 0.15f; stepCfg.max = 200;
            var steps = Fx.Make(transform, "Footsteps", stepCfg); Fx.SetRate(steps, 0);
            CitizenView.StepDust = quality >= 0.7f ? steps : null;
            var spc = Fx.SparkCfg; spc.c0 = new Color(0.75f, 0.9f, 1f, 0.9f); spc.c1 = new Color(0.9f, 0.97f, 1f, 0.8f); spc.additive = false; spc.gravity = 1.4f; spc.speed0 = 3; spc.speed1 = 6; spc.size0 = 0.08f; spc.size1 = 0.18f; spc.life0 = 0.5f; spc.life1 = 1.1f; spc.max = 300; spc.angle = 35;
            _splash = Fx.Make(transform, "Splash", spc); Fx.SetRate(_splash, 0);
            var sc = Fx.GlimmerCfg; sc.rate = 0; _sparkles = Fx.Make(transform, "Sparkles", sc);
            _selectionMat = Mats.NewGlow(new Color(1.4f, 1.1f, 0.5f), 1.2f, 8);
            var selGo = new GameObject("Selection") { layer = Fx.Signs };
            selGo.transform.SetParent(transform, false);
            selGo.AddComponent<MeshFilter>().sharedMesh = Fx.Ring(0.82f, 1f, 48);
            var mr = selGo.AddComponent<MeshRenderer>(); mr.sharedMaterial = _selectionMat; mr.shadowCastingMode = ShadowCastingMode.Off;
            _selection = selGo.transform;
            _selection.gameObject.SetActive(false);
            _crowd = new Crowd(); _sprites = new Sprites(); _herd = new Herd(); _herd.Settle();
            _pigeons = new Pigeons(_herd) { OnFlutter = p => OnFlutter?.Invoke(p) };
            CitizenView.Crowd = _crowd; CitizenView.Sprites = _sprites; CitizenView.Herd = _herd;
            CitizenView.Wall = p => RoofAt(p) > p.y + 1f;
        }

        /// <summary>Attach to a (possibly different) world - used for replays and branches.</summary>
        public void Bind(World w)
        {
            if (_dynamic) Destroy(_dynamic.gameObject);
            _citizens.Clear(); _buildings.Clear(); _props.Clear(); _fires.Clear(); _glimmers.Clear(); _toys.Clear(); _reach.Clear();
            World = w;
            _dynamic = new GameObject("Dynamic").transform; _dynamic.SetParent(transform, false);
            foreach (var b in w.Buildings)
            {
                var house = new BuildingView(b, _dynamic);
                house.Tick(w, w.Time, 0, Atmosphere ? Atmosphere.Night : 0);   // it stands there from the first picture on
                _buildings.Add(house);
            }
            _map.Soon();
            if (Atmosphere) Atmosphere.Snap();
            _mayhem = new Mayhem(_dynamic, _herd);
            BuildCrow();
            var gc = Fx.WindCfg; gc.rate = 0; gc.max = 600;
            _gustFx = Fx.Make(_dynamic, "Gust", gc);
            var sh = _gustFx.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(30, 6, 4);
            Selected = default;
        }

        // ------------------------------------------------------------------ static decoration

        void BuildFences(World w)
        {
            var k = new MeshKit();
            void FenceRect(FieldRect f, bool full, bool gate = false)
            {
                float hx = f.size.x * 0.5f + 1.2f, hz = f.size.z * 0.5f + 1.2f;
                var corners = new[] { new Vector2(-hx, -hz), new Vector2(hx, -hz), new Vector2(hx, hz), new Vector2(-hx, hz) };
                float cs = Mathf.Cos(f.rotation), sn = Mathf.Sin(f.rotation);
                Vector3 W(Vector2 l) { var x = f.center.x + l.x * cs - l.y * sn; var z = f.center.z + l.x * sn + l.y * cs; return TerrainBuilder.Ground(x, z); }
                for (int e = 0; e < 4; e++)
                {
                    if (!full && e % 2 == 1) continue;
                    var a = corners[e]; var b = corners[(e + 1) % 4];
                    int posts = Mathf.CeilToInt(Vector2.Distance(a, b) / 2.6f);
                    for (int i = 0; i <= posts; i++)
                    {
                        var p = W(Vector2.Lerp(a, b, i / (float)posts));
                        if (VillageLayout.DistanceToRiver(new Vec2(p.x, p.z)) < VillageLayout.RiverHalfWidth + 1) continue;
                        k.Box(p + Vector3.up * 0.45f, new Vector3(0.12f, 0.9f, 0.12f), Palette.Timber * 1.2f);
                        if (i < posts && !(gate && e == 3 && i == 0))   // the first gap on the west side is the goats' gate
                        {
                            var q = W(Vector2.Lerp(a, b, (i + 1) / (float)posts));
                            var mid = (p + q) * 0.5f;
                            var dir = q - p;
                            k.M = Matrix4x4.TRS(mid, Quaternion.LookRotation(new Vector3(dir.x, dir.y, dir.z)), Vector3.one);
                            k.Box(new Vector3(0, 0.7f, 0), new Vector3(0.07f, 0.07f, dir.magnitude), Palette.Timber * 1.35f);
                            k.Box(new Vector3(0, 0.38f, 0), new Vector3(0.07f, 0.07f, dir.magnitude), Palette.Timber * 1.35f);
                            k.M = Matrix4x4.identity;
                        }
                    }
                }
            }
            FenceRect(VillageLayout.Pasture, true, true);
            foreach (var f in VillageLayout.Fields) FenceRect(f, false);
            // a little bridge over the river on the east road
            float rx = VillageLayout.RiverX(0);
            var bridgeY = TerrainBuilder.WaterLevel + 0.9f;
            k.Box(new Vector3(rx, bridgeY, 0), new Vector3(VillageLayout.RiverHalfWidth * 2 + 6, 0.35f, 3.4f), Palette.Timber * 1.25f);
            for (int s = -1; s <= 1; s += 2)
            {
                k.Box(new Vector3(rx, bridgeY + 0.6f, s * 1.6f), new Vector3(VillageLayout.RiverHalfWidth * 2 + 6, 0.12f, 0.12f), Palette.Timber);
                for (int i = -4; i <= 4; i++) k.Box(new Vector3(rx + i * 2f, bridgeY + 0.35f, s * 1.6f), new Vector3(0.14f, 0.7f, 0.14f), Palette.Timber);
            }
            for (int s = -1; s <= 1; s += 2)
            {
                // planks up to it from the road, on either bank
                const int Steps = 6;
                for (int i = 0; i < Steps; i++)
                {
                    float a = rx + s * (VillageLayout.BridgeHalfLength + TerrainBuilder.BridgeRamp * i / Steps), b = rx + s * (VillageLayout.BridgeHalfLength + TerrainBuilder.BridgeRamp * (i + 1f) / Steps);
                    float ya = TerrainBuilder.Floor(a, 0) - 0.02f, yb = TerrainBuilder.Floor(b, 0) - 0.02f;
                    k.M = Matrix4x4.TRS(new Vector3((a + b) / 2, (ya + yb) / 2 - 0.12f, 0), Quaternion.Euler(0, 0, Mathf.Atan2(yb - ya, b - a) * Mathf.Rad2Deg), Vector3.one);
                    k.Box(Vector3.zero, new Vector3(Mathf.Abs(b - a) + 0.06f, 0.24f, 3.4f), Palette.Timber * (i % 2 == 0 ? 1.18f : 1.3f));
                }
                k.M = Matrix4x4.identity;
            }
            k.Box(new Vector3(rx - 4, bridgeY - 0.8f, 0), new Vector3(1.2f, 1.6f, 3.6f), Palette.Stone);
            k.Box(new Vector3(rx + 4, bridgeY - 0.8f, 0), new Vector3(1.2f, 1.6f, 3.6f), Palette.Stone);
            // signpost at the east road and a bench by the green
            var sp = TerrainBuilder.Ground(30, -2.5f);
            k.Box(sp + Vector3.up, new Vector3(0.12f, 2, 0.12f), Palette.Timber);
            k.Box(sp + new Vector3(0.6f, 1.7f, 0), new Vector3(1.2f, 0.25f, 0.06f), Palette.PlasterWarm);
            var bench = TerrainBuilder.Ground(20, 15);
            k.Box(bench + Vector3.up * 0.45f, new Vector3(2, 0.1f, 0.5f), Palette.Timber * 1.3f);
            k.Box(bench + new Vector3(-0.8f, 0.22f, 0), new Vector3(0.12f, 0.45f, 0.45f), Palette.Timber);
            k.Box(bench + new Vector3(0.8f, 0.22f, 0), new Vector3(0.12f, 0.45f, 0.45f), Palette.Timber);
            var go = new GameObject("Fences");
            go.transform.SetParent(_static, false);
            go.AddComponent<MeshFilter>().sharedMesh = k.ToMesh("Fences");
            go.AddComponent<MeshRenderer>().sharedMaterial = Mats.Stylized("props", rim: 0.2f);
        }

        // field crops: field 0 and 2 grow wheat and barley, field 1 corn, field 3 cabbages.
        // Five looks a year: sprouts, young, tall and green, ripe, then stubble with stooks drying.
        Mesh[][] _cropKinds;                       // [kind][stage]
        int[] _fieldKind = { 0, 1, 2, 3 };
        readonly List<Matrix4x4[]>[] _fieldBatches = { new List<Matrix4x4[]>(), new List<Matrix4x4[]>(), new List<Matrix4x4[]>(), new List<Matrix4x4[]>() };
        Mesh _stook;
        Matrix4x4[] _fieldStooks;
        readonly Bounds[] _fieldBounds = new Bounds[4];
        Bounds _stookBounds, _barnBounds;

        /// <summary>Culling box around the instances themselves (the ground under the fields is well above zero).</summary>
        static Bounds BoundsOf(List<Matrix4x4> list, float height)
        {
            if (list.Count == 0) return new Bounds();
            var b = new Bounds(list[0].GetColumn(3), Vector3.one);
            foreach (var m in list) b.Encapsulate((Vector3)m.GetColumn(3));
            b.Expand(new Vector3(2f, height * 2f, 2f));
            return b;
        }
        Matrix4x4[] _barnStooks = new Matrix4x4[0];
        int _barnStookCount = -1;

        void BuildCrops(World w)
        {
            _cropMat = Mats.Stylized("crops", wind: 2.4f, foliage: 0.3f, rim: 0.2f, wrap: 0.7f, snow: 0.5f, detail: 2);
            var sprout = new Color(0.52f, 0.78f, 0.32f);
            var barley = new Color(0.88f, 0.8f, 0.5f);
            var stubble = new Color(0.78f, 0.68f, 0.42f);
            Mesh[] Wheat(int s, Color ripe) => new[]
            {
                Foliage.WheatRow(s + 1, sprout, 0.2f, null, 7),
                Foliage.WheatRow(s + 2, Palette.WheatGreen * 1.05f, 0.5f, null),
                Foliage.WheatRow(s + 3, Palette.WheatGreen * 0.95f, 0.85f, Palette.WheatGreen * 1.1f),
                Foliage.WheatRow(s + 4, ripe * 0.92f, 0.95f, ripe * 1.08f),
                Foliage.WheatRow(s + 5, stubble, 0.14f, null, 7),
            };
            _cropKinds = new[]
            {
                Wheat(10, Palette.Wheat),
                new[]
                {
                    Foliage.CornRow(21, 0.25f, sprout, false, false),
                    Foliage.CornRow(22, 0.7f, Palette.WheatGreen, false, false),
                    Foliage.CornRow(23, 1.5f, Palette.WheatGreen * 0.9f, false, false),
                    Foliage.CornRow(24, 1.7f, new Color(0.62f, 0.68f, 0.3f), true, false),
                    Foliage.CornRow(25, 1.0f, Palette.WheatGreen, false, true),
                },
                Wheat(30, barley),
                new[]
                {
                    Foliage.CabbageRow(41, 0.45f, sprout),
                    Foliage.CabbageRow(42, 0.75f, new Color(0.45f, 0.66f, 0.38f)),
                    Foliage.CabbageRow(43, 1.0f, new Color(0.42f, 0.62f, 0.42f)),
                    Foliage.CabbageRow(44, 1.15f, new Color(0.46f, 0.6f, 0.4f)),
                    Foliage.CabbageRow(45, 0.5f, new Color(0.5f, 0.55f, 0.34f)),
                },
            };
            _stook = Foliage.Stook(Palette.Wheat * 0.95f);

            // rows run along each field; phones and low quality get every other row
            float rowGap = TerrainBuilder.RowGap;
            var stooks = new List<Matrix4x4>();
            for (int fi = 0; fi < VillageLayout.Fields.Length; fi++)
            {
                var f = VillageLayout.Fields[fi];
                float cs = Mathf.Cos(f.rotation), sn = Mathf.Sin(f.rotation);
                var list = new List<Matrix4x4>();
                int row = 0;
                for (float lz = -f.size.z * 0.5f + 1.0f; lz < f.size.z * 0.5f - 0.8f; lz += rowGap, row++)
                    for (float lx = -f.size.x * 0.5f + 1.0f; lx < f.size.x * 0.5f - 0.8f; lx += 1.0f)
                    {
                        float x = f.center.x + lx * cs - lz * sn, z = f.center.z + lx * sn + lz * cs;
                        float jitter = ((Mathf.Abs(lx * 7.31f + row * 3.7f) % 1f) - 0.5f) * 12f;
                        list.Add(Matrix4x4.TRS(TerrainBuilder.Ground(x, z), Quaternion.Euler(0, f.rotation * -Mathf.Rad2Deg + jitter, 0), Vector3.one));
                        // after the harvest, stooks stand in loose lines across the grain fields
                        if (_fieldKind[fi] != 3 && _fieldKind[fi] != 1 && row % 4 == 1 && Mathf.RoundToInt(lx) % 4 == 0)
                            stooks.Add(Matrix4x4.TRS(TerrainBuilder.Ground(x, z), Quaternion.Euler(0, jitter * 9, 0), Vector3.one * 1.1f));
                    }
                for (int i = 0; i < list.Count; i += 1023) _fieldBatches[fi].Add(list.GetRange(i, Mathf.Min(1023, list.Count - i)).ToArray());
                _fieldBounds[fi] = BoundsOf(list, 2.5f);
            }
            _fieldStooks = stooks.Count > 1023 ? stooks.GetRange(0, 1023).ToArray() : stooks.ToArray();
            _stookBounds = BoundsOf(stooks, 1.5f);
        }

        /// <summary>Which look the fields have today: 0 sprouts, 1 young, 2 tall green, 3 ripe, 4 stubble; -1 bare (winter).</summary>
        static int CropStage(double t)
        {
            var season = SimTime.SeasonOf((long)t);
            int d = SimTime.DayOfSeason((long)t);
            return season switch
            {
                Season.Spring => d <= 3 ? 0 : 1,
                Season.Summer => d <= 4 ? 2 : 3,
                Season.Autumn => d <= 4 ? 3 : 4,
                _ => -1
            };
        }

        static Mesh BirdMesh(Color c, float span, out Mesh wing)
        {
            var k = new MeshKit();
            k.Blob(Vector3.zero, new Vector3(0.14f, 0.12f, 0.32f) * span, c, 3, 0.05f, 0);
            k.Blob(new Vector3(0, 0.05f, 0.3f) * span, new Vector3(0.09f, 0.09f, 0.1f) * span, c, 4, 0.05f, 0);
            k.Cone(new Vector3(0, 0.05f, 0.38f) * span, 0.03f * span, 0.12f * span, 4, Palette.Brass * 0.7f);
            var w = new MeshKit();
            w.Tri(Vector3.zero, new Vector3(0.8f, 0, -0.1f) * span, new Vector3(0, 0, -0.3f) * span, c);
            w.Tri(new Vector3(0, 0, -0.3f) * span, new Vector3(0.8f, 0, -0.1f) * span, Vector3.zero, c);
            wing = w.ToMesh("Wing");
            return k.ToMesh("Bird");
        }

        void BuildAnimals()
        {
            var mat = Mats.Stylized("animals", rim: 0.4f, wrap: 0.6f);
            var body = BirdMesh(new Color(0.25f, 0.22f, 0.2f), 0.7f, out var wing);
            for (int i = 0; i < 13; i++) // 7 swallows high up, 6 sparrows flitting low over the green
            {
                var go = new GameObject("Swallow" + i);
                go.transform.SetParent(_static, false);
                go.AddComponent<MeshFilter>().sharedMesh = body;
                go.AddComponent<MeshRenderer>().sharedMaterial = mat;
                AddWings(go.transform, wing, mat, out _, out _);
                if (i >= 7) go.transform.localScale = Vector3.one * 0.6f;
                _flock.Add(go.transform);
            }
        }

        static void AddWings(Transform t, Mesh wing, Material mat, out Transform l, out Transform r)
        {
            var wl = new GameObject("WingL"); wl.transform.SetParent(t, false);
            wl.AddComponent<MeshFilter>().sharedMesh = wing; wl.AddComponent<MeshRenderer>().sharedMaterial = mat;
            wl.transform.localScale = new Vector3(-1, 1, 1);
            var wr = new GameObject("WingR"); wr.transform.SetParent(t, false);
            wr.AddComponent<MeshFilter>().sharedMesh = wing; wr.AddComponent<MeshRenderer>().sharedMaterial = mat;
            l = wl.transform; r = wr.transform;
        }

        void BuildCrow()
        {
            var mat = Mats.Stylized("crow", rim: 0.6f, gloss: 0.4f);
            var body = BirdMesh(new Color(0.08f, 0.08f, 0.1f), 1.3f, out var wing);
            var go = new GameObject("Crow");
            go.transform.SetParent(_dynamic, false);
            go.AddComponent<MeshFilter>().sharedMesh = body;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            AddWings(go.transform, wing, mat, out _crowWingL, out _crowWingR);
            _crow = go.transform;
        }

        // ------------------------------------------------------------------ per-frame

        public void Tick(double t, float dt, float simSpeed, Camera cam)
        {
            var w = World;
            if (w == null) return;

            _simSpeed = simSpeed;
            CitizenView.CameraPos = cam ? cam.transform.position : Vector3.zero;
            if (cam) CitizenView.CameraFacing = cam.transform.rotation;
            float step = simSpeed <= 0 ? 0 : dt * Mathf.Clamp(simSpeed / 120f, 1f, 2.2f);   // how much acting time passes
            _crowd.Begin(); _sprites.Begin(); _herd.Begin(); _feet.Clear(); InSight.Clear();
            // villagers
            foreach (var c in w.Citizens)
            {
                if (!_citizens.TryGetValue(c.id, out var v))
                {
                    if (!c.IsActive) continue;
                    v = CitizenView.Create(_dynamic, c, (long)t);
                    _citizens[c.id] = v;
                }
                if (!c.IsActive) { if (v) { Destroy(v.gameObject); } _citizens.Remove(c.id); continue; }
                v.Tick(w, c, t, dt, simSpeed);
                if (v.Visible) InSight.Add(v);
                if (v.Visible && v.transform.position.x < 12 && v.transform.position.x > -12) _feet.Add(new Vector2(v.transform.position.x, v.transform.position.z));
            }

            foreach (var bv in _buildings) bv.Tick(w, t, dt, Atmosphere ? Atmosphere.Night : 0);
            _map.Tick(w, t, Atmosphere ? Atmosphere.Night : 0);
            TickProps(t, dt, step);
            _mayhem.Tick(w, t, step);
            DrawLoose?.Invoke(_herd, _mayhem, dt);
            if (_mayhem.Bolting(w, t, out var bolts)) _pigeons.Scare(bolts, 5f);
            _pigeons.Tick(step, Atmosphere && Atmosphere.Night > 0.5f, _feet);
            _herd.Tick(step, Atmosphere && Atmosphere.Night > 0.6f);
            TickFires(dt);
            TickGlimmers(t);
            TickBirds(t, dt);
            TickGust(t);
            TickSelection(t, dt);
            TickWisher();
            TickOpportunities(dt);
            TickArmedTargets(t);
            TickTownDay(dt);

            if (Foliage != null) Foliage.Draw(cam);
            DrawCrops(t, cam);
            _crowd.Draw(); _herd.Draw(); _sprites.Draw();
        }

        /// <summary>How much of a crowd is being drawn, and in how many goes (for the tests in a browser).</summary>
        public string CrowdDebug() => $"{_crowd.People} villagers in {_crowd.Draws} draws, {_toys.Count} toys, {World.Runners.Count} runners, {World.Happenings.Count} happenings";

        /// <summary>What the fields are drawing right now (for the showcase log).</summary>
        public string CropDebug(double t)
        {
            int stage = CropStage(t);
            var sb = new System.Text.StringBuilder($"crop stage {stage}, mat {(_cropMat ? _cropMat.shader.name : "null")}, barn stooks {_barnStookCount}");
            for (int fi = 0; fi < _fieldBatches.Length; fi++)
            {
                int n = 0; foreach (var b in _fieldBatches[fi]) n += b.Length;
                var m = stage >= 0 ? _cropKinds[_fieldKind[fi]][stage] : null;
                sb.Append($" | field {fi}: {n} rows, mesh {(m ? m.vertexCount : -1)} verts, bounds {_fieldBounds[fi].center} {_fieldBounds[fi].size}");
            }
            return sb.ToString();
        }

        void DrawCrops(double t, Camera cam)
        {
            int stage = CropStage(t);
            var rp = new RenderParams(_cropMat) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = true };
            if (stage >= 0)
                for (int fi = 0; fi < _fieldBatches.Length; fi++)
                {
                    rp.worldBounds = _fieldBounds[fi];
                    var m = _cropKinds[_fieldKind[fi]][stage];
                    foreach (var b in _fieldBatches[fi]) Graphics.RenderMeshInstanced(rp, m, 0, b, b.Length);
                }
            rp.worldBounds = _stookBounds;
            if (stage == 4 && _fieldStooks.Length > 0) Graphics.RenderMeshInstanced(rp, _stook, 0, _fieldStooks, _fieldStooks.Length);

            // the barn yard: one stook for every two days of food in store, so the harvest you see is the harvest you have
            var w = World;
            var barn = w?.FirstBuilding(BuildingType.Barn, true);
            if (barn == null) return;
            int n = Mathf.Clamp(Mathf.RoundToInt(w.DaysOfFood / 2f), 0, 16);
            if (n != _barnStookCount)
            {
                _barnStookCount = n;
                _barnStooks = new Matrix4x4[n];
                var node = w.Nav.Node(w.Nav["Barn"]).pos;
                for (int i = 0; i < n; i++)
                {
                    float x = node.x + 1.6f + (i % 4) * 1.05f, z = node.z - 1.2f - (i / 4) * 1.05f;
                    _barnStooks[i] = Matrix4x4.TRS(TerrainBuilder.Ground(x, z), Quaternion.Euler(0, i * 47, 0), Vector3.one * 1.15f);
                }
                _barnBounds = BoundsOf(new List<Matrix4x4>(_barnStooks), 1.5f);
            }
            if (n > 0)
            {
                var rpb = rp; rpb.worldBounds = _barnBounds;
                Graphics.RenderMeshInstanced(rpb, _stook, 0, _barnStooks, n);
            }
        }

        void TickProps(double t, float dt, float step)
        {
            var w = World;
            foreach (var p in w.Props)
            {
                if (p.type == PropType.CrowNest) continue;
                if (World.IsToy(p.type))
                {
                    if (!_toys.TryGetValue(p.id, out var tv)) _toys[p.id] = tv = new ToyView(p, _dynamic);
                    tv.Tick(w, p, t, step, _herd, _mayhem);
                    continue;
                }
                if (!_props.TryGetValue(p.id, out var pv)) { pv = new PropView(p, _dynamic); _props[p.id] = pv; }
                pv.Tick(w, p, t, dt, Atmosphere ? Atmosphere.Night : 0, Selected.kind == PickKind.Prop && Selected.id == p.id, Loose(p.id));
            }
        }

        void TickFires(float dt)
        {
            foreach (var f in World.Fires)
            {
                _fires.TryGetValue(f.id, out var fv);
                if (f.active && fv == null) { fv = new FireView(f, World.GetBuilding(f.buildingId), _dynamic); _fires[f.id] = fv; }
                if (fv != null) { fv.Tick(f, dt); if (!f.active && fv.Done) { fv.Dispose(); _fires.Remove(f.id); } }
            }
        }

        void TickGlimmers(double t)
        {
            foreach (var g in World.Glimmers)
            {
                bool active = g.until > t;
                int idx = _glimmers.FindIndex(x => x.g == g);
                if (active && idx < 0)
                {
                    var pos = TerrainBuilder.Ground(g.pos) + Vector3.up * 1.9f;
                    var ps = Fx.Make(_dynamic, "Glimmer", Fx.GlimmerCfg, pos);
                    var l = Fx.PointLight(ps.transform, new Color(1f, 0.85f, 0.5f), 6, 2.5f, Vector3.zero);
                    _glimmers.Add((g, ps, l));
                }
                else if (!active && idx >= 0)
                {
                    var e = _glimmers[idx];
                    if (e.ps) { Fx.SetRate(e.ps, 0); e.ps.gameObject.AddComponent<AutoDestroy>().after = 3; }
                    if (e.l) Destroy(e.l.gameObject);
                    _glimmers.RemoveAt(idx);
                }
            }
            float pulse = 2f + Mathf.Sin(Time.time * 4) * 0.8f;
            foreach (var e in _glimmers)
            {
                if (e.l) e.l.intensity = pulse;
                if (!e.ps) continue;
                bool held = LightHeld.HasValue && LightHeld.Value.citizen == e.g.citizenId;
                var to = held ? LightHeld.Value.at : TerrainBuilder.Ground(e.g.pos) + Vector3.up * 1.9f;
                if ((to - e.ps.transform.position).sqrMagnitude > 1e-4f) e.ps.transform.position = Vector3.Lerp(e.ps.transform.position, to, 1 - Mathf.Exp(-Time.unscaledDeltaTime * (held ? 18 : 3)));
            }
        }

        const float CrowHigh = 4.6f;
        float _crowIn, _crowLeft; Vector3 _crowFrom;
        GameObject _load; ItemType? _loadIs;

        /// <summary>What the crow has in its claws, and what falls when it lets go.</summary>
        void CrowLoad(BirdFlight active, double t)
        {
            bool falls = active != null && active.end - active.start <= World.Overhead;
            var item = active != null ? active.item : World.CrowHas;
            bool show = CrowOver.HasValue || falls;
            if (show && (_load == null || _loadIs != item))
            {
                if (_load) Destroy(_load);
                _load = new GameObject("CrowLoad"); _load.transform.SetParent(_dynamic, false);
                _load.AddComponent<MeshFilter>().sharedMesh = PropView.ItemMesh(item);
                _load.AddComponent<MeshRenderer>().sharedMaterial = Mats.Stylized("props", rim: 0.3f);
                _load.transform.localScale = Vector3.one * 1.8f;      // small things, seen from far above
                _loadIs = item;
            }
            if (_load == null) return;
            if (_load.activeSelf != show) _load.SetActive(show);
            if (!show) return;
            var at = _crow.position + Vector3.down * 0.55f;
            if (falls)
            {
                float u = Mathf.Clamp01((float)((t - active.start) / (active.end - active.start)));
                at = Vector3.Lerp(at, TerrainBuilder.Ground(active.to) + Vector3.up * (active.targetId >= 0 ? 1.7f : 0.1f), u * u);
                _load.transform.rotation = Quaternion.Euler(u * 420, u * 200, 0);
            }
            else _load.transform.rotation = _crow.rotation;
            _load.transform.position = at;
            var g = TerrainBuilder.Ground(at.x, at.z);
            _sprites.Shadow(g, 0.75f, 0.42f);
        }

        void TickBirds(double t, float dt)
        {
            // the crow: perched by the oak unless one of its flights is under way
            BirdFlight active = null;
            foreach (var b in World.Birds) if (!b.landed && b.end > t && b.start <= t) active = b;
            var oak = TerrainBuilder.Ground(VillageLayout.OakPos) + new Vector3(1.5f, 11.5f, 0.5f);
            Vector3 pos; Quaternion rot; float flap;
            if (CrowOver.HasValue)
            {
                // it comes at once, in a wide sweep, and then stays over the finger
                if (_crowIn <= 0) _crowFrom = _crow.position;
                _crowIn = Mathf.Min(1, _crowIn + Time.unscaledDeltaTime * 2.2f);
                float u = _crowIn * _crowIn * (3 - 2 * _crowIn);
                var over = CrowOver.Value + Vector3.up * (CrowHigh + Mathf.Sin(Time.unscaledTime * 5) * 0.12f);
                pos = Vector3.Lerp(_crowIn < 1 ? _crowFrom : _crow.position, over, _crowIn < 1 ? u : 1 - Mathf.Exp(-Time.unscaledDeltaTime * 16));
                var way = pos - _crow.position; way.y = 0;
                rot = Quaternion.Slerp(_crow.rotation, way.magnitude > 0.02f ? Quaternion.LookRotation(way) : Quaternion.Euler(0, _crow.eulerAngles.y, 0), 1 - Mathf.Exp(-Time.unscaledDeltaTime * 9));
                flap = Mathf.Sin(Time.unscaledTime * 17) * 52;
            }
            else if (active != null && active.end - active.start <= World.Overhead)
            {
                // it has let go, and looks after it
                pos = _crow.position; rot = _crow.rotation; flap = Mathf.Sin(Time.time * 17) * 52;
                _crowIn = 0; _crowLeft = 1;
            }
            else if (active != null)
            {
                float u = Mathf.Clamp01((float)((t - active.start) / (active.end - active.start)));
                var a = oak; var b = TerrainBuilder.Ground(active.to) + Vector3.up * 2.5f;
                pos = Vector3.Lerp(a, b, u) + Vector3.up * Mathf.Sin(u * Mathf.PI) * 18f;
                var ahead = Vector3.Lerp(a, b, Mathf.Min(1, u + 0.02f)) + Vector3.up * Mathf.Sin(Mathf.Min(1, u + 0.02f) * Mathf.PI) * 18f;
                rot = Quaternion.LookRotation((ahead - pos).sqrMagnitude > 1e-4f ? ahead - pos : Vector3.forward);
                flap = Mathf.Sin(Time.time * 14) * 50;
            }
            else
            {
                // lazy circles above the oak
                float a = (float)(t * 0.0025);
                pos = oak + new Vector3(Mathf.Cos(a) * 6, 4 + Mathf.Sin(a * 2) * 1.5f, Mathf.Sin(a) * 6);
                rot = Quaternion.LookRotation(new Vector3(-Mathf.Sin(a), 0, Mathf.Cos(a)));
                flap = Mathf.Sin(Time.time * 6) * 25;
                if (_crowIn > 0) { _crowIn = 0; _crowLeft = 1; }
                if (_crowLeft > 0)
                {
                    // home again, not from one picture to the next
                    _crowLeft -= Time.unscaledDeltaTime * 0.45f;
                    var on = Vector3.MoveTowards(_crow.position, pos, Time.unscaledDeltaTime * 34);
                    if ((on - _crow.position).sqrMagnitude > 1e-5f) rot = Quaternion.Slerp(_crow.rotation, Quaternion.LookRotation(on - _crow.position), 1 - Mathf.Exp(-Time.unscaledDeltaTime * 6));
                    if ((on - pos).sqrMagnitude < 0.01f) _crowLeft = 0;
                    pos = on; flap = Mathf.Sin(Time.time * 13) * 45;
                }
            }
            _crow.position = pos; _crow.rotation = rot;
            CrowLoad(active, t);
            _crowWingL.localRotation = Quaternion.Euler(0, 0, -flap);
            _crowWingR.localRotation = Quaternion.Euler(0, 0, flap);

            var eye = CitizenView.CameraPos;
            for (int i = 0; i < _flock.Count; i++)
            {
                float a = Time.time * 0.25f + i * 0.4f;
                bool low = i >= 7;
                Vector3 Path(float aa) => low
                    ? new Vector3(Mathf.Cos(aa * 1.1f) * 26 + 4, 6.5f + Mathf.Abs(Mathf.Sin(aa * 6f + i)) * 1.6f, Mathf.Sin(aa * 0.8f) * 20)
                    : new Vector3(Mathf.Cos(aa * 0.7f) * 70, 32 + Mathf.Sin(aa * 1.3f + i) * 4, Mathf.Sin(aa * 0.9f) * 50 - 10);
                if (low) a = Time.time * 0.32f + i * 0.9f;
                var c = Path(a);
                if (low) c.y += TerrainBuilder.Height(c.x, c.z);
                var off = new Vector3(Mathf.Cos(i * 2.1f) * 3, Mathf.Sin(i * 1.7f), Mathf.Sin(i * 2.1f) * 3);
                var p = c + off;
                var next = Path(a + 0.01f) + off;
                if (low) next.y += TerrainBuilder.Height(next.x, next.z);
                // one that crosses right in front of the camera is only a big dark shape
                bool near = (p - eye).sqrMagnitude < (low ? 16 * 16 : 30 * 30);
                if (_flock[i].gameObject.activeSelf == near) _flock[i].gameObject.SetActive(!near);
                if (near) continue;
                _flock[i].position = p;
                _flock[i].rotation = Quaternion.LookRotation(next - p);
                float f = Mathf.Sin(Time.time * 12 + i) * 45;
                _flock[i].GetChild(0).localRotation = Quaternion.Euler(0, 0, -f);
                _flock[i].GetChild(1).localRotation = Quaternion.Euler(0, 0, f);
            }
        }

        void TickGust(double t)
        {
            var g = World.Gust;
            bool on = g != null && g.end > t && t - g.start < 10 * SimTime.Minute;
            Fx.SetRate(_gustFx, on ? 220 : 0);
            if (on)
            {
                var dir = new Vector3(g.dir.x, 0, g.dir.z);
                _gustFx.transform.position = TerrainBuilder.Ground(g.origin) + Vector3.up * 3 - dir * 12;
                _gustFx.transform.rotation = Quaternion.LookRotation(dir);
                var sh = _gustFx.shape; sh.rotation = Vector3.zero;
                var m = _gustFx.main; m.startSpeed = 22; m.simulationSpace = ParticleSystemSimulationSpace.World;
            }
        }

        void TickOpportunities(float dt)
        {
            _oppTimer -= Time.unscaledDeltaTime;
            if (_oppTimer <= 0)
            {
                _oppTimer = 0.5f;
                Opportunities.Clear();
                if (ShowOpportunities) Opportunities.AddRange(World.FindOpportunities(4));
            }
            while (_oppMarkers.Count < Opportunities.Count)
            {
                var go = new GameObject("Opportunity") { layer = Fx.Signs };
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = Fx.Ring(0.7f, 1f, 40);
                var m = Mats.NewGlow(new Color(1.6f, 1.2f, 0.4f), 2.4f, 6);
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = m; mr.shadowCastingMode = ShadowCastingMode.Off;
                _oppMarkers.Add((go.transform, m));
            }
            float tm = Time.unscaledTime;
            for (int i = 0; i < _oppMarkers.Count; i++)
            {
                var (tr, m) = _oppMarkers[i];
                bool on = i < Opportunities.Count;
                if (tr.gameObject.activeSelf != on) tr.gameObject.SetActive(on);
                if (!on) continue;
                var o = Opportunities[i];
                // a quick double flash every second and a half, gold for Nudge, violet for Distract
                float ph = (tm * 0.66f + i * 0.23f) % 1f;
                float flash = Mathf.Max(Mathf.Exp(-ph * 9f), Mathf.Exp(-Mathf.Abs(ph - 0.22f) * 18f) * 0.7f);
                // keep the hue under bloom: moderate HDR values so violet stays violet (bright values wash out to white)
                var baseCol = o.power == PowerType.Distract ? new Color(0.8f, 0.32f, 1.35f) : new Color(1.35f, 0.95f, 0.28f);
                m.SetColor("_Color", baseCol * (0.6f + flash * 0.9f * Mathf.Min(1f, o.heat)));
                float s = (1.6f + ph * 1.4f) * (o.heat > 1.05f ? 1.5f : 1f); // the guided moment gets a bigger ring
                tr.position = TerrainBuilder.Ground(o.pos) + Vector3.up * 0.15f;
                tr.localScale = new Vector3(s, 1, s);
            }
        }


        // ------------------------------------------------------------------ town days: the map changes

        GameObject _fairDecor, _royalDecor;
        Transform _river;
        float _riverBaseY = float.NaN, _flood;

        GameObject BuildDecor(string name, bool royal)
        {
            var k = new MeshKit();
            var green = World.Nav.Node(World.Nav["Green"]).pos;
            var g = TerrainBuilder.Ground(green.x, green.z);
            if (!royal)
            {
                // four stalls with striped awnings around the green
                Color[] awn = { new Color(0.85f, 0.25f, 0.22f), new Color(0.25f, 0.45f, 0.8f), new Color(0.9f, 0.75f, 0.25f), new Color(0.35f, 0.65f, 0.35f) };
                for (int i = 0; i < 4; i++)
                {
                    float a = i * Mathf.PI * 0.5f + 0.4f;
                    var c = g + new Vector3(Mathf.Cos(a) * 9f, 0, Mathf.Sin(a) * 9f);
                    k.Box(c + new Vector3(0, 0.5f, 0), new Vector3(2.2f, 1f, 1.2f), Palette.Timber * 1.3f);
                    foreach (var sx in new[] { -1f, 1f }) foreach (var sz in new[] { -1f, 1f })
                        k.Box(c + new Vector3(sx * 1.05f, 1.2f, sz * 0.55f), new Vector3(0.1f, 2.4f, 0.1f), Palette.Timber);
                    for (int s = 0; s < 5; s++)
                        k.Box(c + new Vector3(-1.0f + s * 0.5f, 2.45f, 0), new Vector3(0.5f, 0.12f, 1.5f), s % 2 == 0 ? awn[i] : Color.white * 0.95f);
                    k.Box(c + new Vector3(-0.5f, 1.12f, 0), new Vector3(0.4f, 0.25f, 0.4f), awn[(i + 1) % 4]);
                    k.Box(c + new Vector3(0.5f, 1.12f, 0.1f), new Vector3(0.5f, 0.2f, 0.3f), Palette.Wheat);
                }
                // bunting: a ring of little flags on poles
                for (int i = 0; i < 6; i++)
                {
                    float a0 = i * Mathf.PI / 3f, a1 = (i + 1) * Mathf.PI / 3f;
                    var p0 = g + new Vector3(Mathf.Cos(a0) * 13f, 0, Mathf.Sin(a0) * 13f);
                    var p1 = g + new Vector3(Mathf.Cos(a1) * 13f, 0, Mathf.Sin(a1) * 13f);
                    k.Box(p0 + Vector3.up * 1.75f, new Vector3(0.12f, 3.5f, 0.12f), Palette.Timber);
                    for (int f = 1; f < 8; f++)
                    {
                        float u = f / 8f;
                        var q = Vector3.Lerp(p0, p1, u) + Vector3.up * (3.3f - Mathf.Sin(u * Mathf.PI) * 0.6f);
                        k.Box(q, new Vector3(0.28f, 0.32f, 0.04f), awn[(i + f) % 4]);
                    }
                }
            }
            else
            {
                // royal visit: tall banners in blue and gold along the road into the green
                for (int i = 0; i < 6; i++)
                {
                    var c = g + new Vector3(-12f + i * 4.8f, 0, i % 2 == 0 ? -7f : 7f);
                    k.Box(c + Vector3.up * 2.6f, new Vector3(0.14f, 5.2f, 0.14f), Palette.Timber * 0.8f);
                    k.Box(c + new Vector3(0, 4.1f, 0.0f), new Vector3(0.9f, 1.8f, 0.05f), new Color(0.18f, 0.25f, 0.62f));
                    k.Box(c + new Vector3(0, 4.1f, 0.03f), new Vector3(0.35f, 0.35f, 0.05f), new Color(0.95f, 0.78f, 0.25f));
                    k.Box(c + new Vector3(0, 5.25f, 0), new Vector3(0.22f, 0.22f, 0.22f), new Color(0.95f, 0.78f, 0.25f));
                }
            }
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = k.ToMesh(name);
            go.AddComponent<MeshRenderer>().sharedMaterial = Mats.Stylized("props", rim: 0.3f);
            return go;
        }

        void TickTownDay(float dt)
        {
            var w = World;
            if (w == null) return;
            bool fair = w.IsTownDay(TownKind.Fair), royal = w.IsTownDay(TownKind.RoyalVisit), flood = w.IsTownDay(TownKind.Flood);
            if (fair && !_fairDecor) _fairDecor = BuildDecor("FairDecor", false);
            if (royal && !_royalDecor) _royalDecor = BuildDecor("RoyalDecor", true);
            if (_fairDecor && _fairDecor.activeSelf != fair) _fairDecor.SetActive(fair);
            if (_royalDecor && _royalDecor.activeSelf != royal) _royalDecor.SetActive(royal);
            // the river swells over the low meadows on a flood day and sinks back afterwards
            if (!_river && _static) _river = _static.Find("River");
            if (_river)
            {
                if (float.IsNaN(_riverBaseY)) _riverBaseY = _river.localPosition.y;
                _flood = Mathf.MoveTowards(_flood, flood ? 1f : 0f, dt * 0.25f);
                var lp = _river.localPosition; lp.y = _riverBaseY + _flood * 0.9f; _river.localPosition = lp;
            }
        }
        void TickArmedTargets(double t)
        {
            int n = 0;
            void Ring(Vector3 at, float r, bool valid, int crowd = 0)
            {
                if (n >= _targetRings.Count)
                {
                    var go = new GameObject("Target") { layer = Fx.Signs };
                    go.transform.SetParent(transform, false);
                    go.AddComponent<MeshFilter>().sharedMesh = Fx.Ring(0.84f, 1f, 32);
                    var m = Mats.NewGlow(Color.white, 1.2f, 4);
                    var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = m; mr.shadowCastingMode = ShadowCastingMode.Off;
                    _targetRings.Add((go.transform, m));
                }
                var (tr, mat) = _targetRings[n++];
                if (!tr.gameObject.activeSelf) tr.gameObject.SetActive(true);
                tr.position = at + Vector3.up * 0.1f;
                float pulse = valid ? 1 + Mathf.Sin(Time.unscaledTime * (crowd > 0 ? 8f : 5f) + n) * (crowd > 0 ? 0.13f : 0.08f) : 1;
                tr.localScale = new Vector3(r * pulse, 1, r * pulse);
                // gold when somebody is standing right where it would hurt
                mat.SetColor("_Color", !valid ? new Color(0.22f, 0.22f, 0.26f) : crowd > 0 ? Palette.Fate * (0.85f + 0.12f * Mathf.Min(4, crowd)) : new Color(0.5f, 1.3f, 1.7f));
            }
            if (ByHand) { }
            else if (Armed == PowerType.Nudge)
            {
                foreach (var p in World.Props)
                {
                    if (!p.active || !p.nudgeable) continue;
                    if (World.IsToy(p.type)) { Ring(TerrainBuilder.Ground(p.pos), ToyView.Ring(p.type), p.state == 0, Reach(p)); continue; }
                    bool valid = (p.type != PropType.Lantern && p.type != PropType.Cart) || p.state == 0;
                    var pos = p.type == PropType.Cart ? World.CartPosition(t) : p.pos;
                    Ring(TerrainBuilder.Ground(pos), p.type == PropType.Cart ? 2.4f : 1.1f, valid);
                }
            }
            else if (Armed == PowerType.Distract || Armed == PowerType.Beckon || Armed == PowerType.Drop)
            {
                foreach (var kv in _citizens)
                {
                    if (!kv.Value || !kv.Value.Visible) continue;
                    var c = World.GetCitizen(kv.Key);
                    if (c == null) continue;
                    bool valid = World.IsAwakeOutside(c) && (Armed == PowerType.Distract ? c.activity.kind != ActivityKind.Distracted : Armed != PowerType.Beckon || !c.offMapResident);
                    if (valid || Armed != PowerType.Drop) Ring(kv.Value.transform.position, 0.9f, valid);
                }
            }
            for (int i = n; i < _targetRings.Count; i++) if (_targetRings[i].t.gameObject.activeSelf) _targetRings[i].t.gameObject.SetActive(false);
        }

        /// <summary>The villager whose wish is open: a star keeps popping up over their head. -1 = nobody.</summary>
        public int Wisher = -1;

        void TickWisher()
        {
            if (Wisher >= 0 && _citizens.TryGetValue(Wisher, out var v) && v && v.Visible && v.Quiet && !v.Acting) v.Feel(Feeling.Star, 2.4f);
        }

        /// <summary>How many people a toy would reach if it went off now (worked out a few times a second).</summary>
        public int Reach(Prop p)
        {
            if (Time.unscaledTime > _reachTimer) { _reachTimer = Time.unscaledTime + 0.4f; _reach.Clear(); }
            if (!_reach.TryGetValue(p.id, out int n)) _reach[p.id] = n = p.state == 0 ? World.InReach(p) : 0;
            return n;
        }

        void TickSelection(double t, float dt)
        {
            Vector3? at = null; float r = 1.2f;
            switch (Selected.kind)
            {
                case PickKind.Citizen:
                    if (_citizens.TryGetValue(Selected.id, out var cv) && cv.Visible) at = cv.transform.position; break;
                case PickKind.Prop:
                    var p = World.GetProp(Selected.id);
                    if (p != null && p.active) { at = TerrainBuilder.Ground(p.type == PropType.Cart ? World.CartPosition(t) : p.pos); r = p.type == PropType.Cart ? 2.6f : World.IsToy(p.type) ? ToyView.Ring(p.type) : 1.0f; }
                    break;
                case PickKind.Building:
                    var b = World.GetBuilding(Selected.id);
                    if (b != null) { at = TerrainBuilder.Ground(b.pos); r = Mathf.Max(b.size.x, b.size.z) * 0.75f; }
                    break;
            }
            _selection.gameObject.SetActive(at.HasValue);
            if (at.HasValue)
            {
                _ripplePhase += dt;
                float s = r * (1 + Mathf.Sin(_ripplePhase * 3) * 0.06f);
                _selection.position = at.Value + Vector3.up * 0.12f;
                _selection.localScale = new Vector3(s, 1, s);
            }
        }

        // ------------------------------------------------------------------ events and effects

        // ------------------------------------------------------------------ acting it out

        CitizenView Seen(int[] who, int i) => i < who.Length && _citizens.TryGetValue(who[i], out var v) && v && v.Visible ? v : null;

        /// <summary>People close enough to have seen it, a few at most.</summary>
        void Onlookers(Vector3 at, float reach, int most, Action<CitizenView> what)
        {
            foreach (var kv in _citizens)
            {
                if (most <= 0) return;
                var v = kv.Value;
                if (!v || !v.Visible || v.Acting || (v.transform.position - at).sqrMagnitude > reach * reach) continue;
                what(v); most--;
            }
        }

        static void Pair(CitizenView a, CitizenView b, float secs)
        {
            if (a && b) { a.LookAt(b.transform.position, secs); b.LookAt(a.transform.position, secs); }
        }

        /// <summary>Whatever the simulation says happened to people, they act out: it only knows that, never how.</summary>
        void ActOut(SimEvent e)
        {
            if (_simSpeed > 2000 || _simSpeed <= 0) return;   // years are flying by: nobody could follow it
            bool fate = e.roots.Length > 0;
            var a = Seen(e.actors, 0); var b = Seen(e.actors, 1);
            var at = e.hasPos ? TerrainBuilder.Ground(e.pos) : a ? a.transform.position : Vector3.zero;
            if (e.look != Look.None && e.look != Look.Laugh && (e.hasPos || a)) _pigeons.Scare(at, e.look == Look.Quarrel ? 5f : 15f);
            switch (e.look)
            {
                case Look.Fall: a?.Fall(e.id, fate); return;
                case Look.Slip: a?.Fall(1, fate); return;
                case Look.Bonk:
                    a?.Fall(2, fate);
                    foreach (var tv in _toys) if (World.GetProp(tv.Key) is Prop sign && sign.type == PropType.ShopSign && e.hasPos && Vec2.Distance(sign.pos, e.pos) < 5f) tv.Value.Bonked();
                    return;
                case Look.Fly: a?.Fly(2.4f, fate); return;
                case Look.Bowled: a?.Fly(1.5f, fate); return;
                case Look.Splat:
                    if (!a) return;
                    a.Fall(1, fate); a.Melon(7f); a.Feel(Feeling.Dizzy, 3.4f);
                    _mayhem.Juice(a.HeadPosition, 26);
                    return;
                case Look.Butt: a?.Fly(1.8f, fate); return;
                case Look.Frog: if (a) { a.Wear(true, 9f); a.Act("confused", 2.8f, fate, "no", 2.4f); a.Feel(Feeling.Shout, 3f); } return;
                case Look.Sheet:
                    if (!a) return;
                    if (SheetFrom.HasValue) { _mayhem.SendSheet(SheetFrom.Value, a); return; }
                    foreach (var p in World.Props) if (p.type == PropType.Laundry) { _mayhem.SendSheet(TerrainBuilder.Ground(p.pos) + Vector3.up * 1.9f, a); return; }
                    a.Wear(false, 5f);
                    return;
                case Look.Bees: if (a) { a.Bees(6.5f); a.Feel(Feeling.Fright, 3.5f); } return;
                case Look.Laugh:
                {
                    var butt = Seen(e.actors, e.actors.Length - 1);
                    for (int i = 0; i + 1 < e.actors.Length; i++)
                    {
                        var v = Seen(e.actors, i);
                        if (!v) continue;
                        if (butt) v.LookAt(butt.transform.position, 4f);
                        v.Act(i % 3 == 0 ? "clap" : i % 3 == 1 ? "cheer_one" : "cheer", 3f + i * 0.2f, fate);
                        v.Feel(Feeling.Laugh, 3.4f);
                    }
                    if (butt && !butt.Acting) { butt.Act("arms_folded", 2.4f, false); butt.Feel(Feeling.Angry, 2.4f); }
                    return;
                }
                case Look.Dance: for (int i = 0; i < e.actors.Length; i++) Seen(e.actors, i)?.Feel(Feeling.Note, 5f + i % 4); return;
                case Look.Wonder: for (int i = 0; i < e.actors.Length; i++) { var v = Seen(e.actors, i); if (v) { v.LookAt(at, 6f); v.Feel(Feeling.Star, 4f + i % 3); } } return;
                case Look.Quarrel:
                    Pair(a, b, 5f);
                    if (a) { a.Act("insult", 2.7f, fate, "angry", 1.6f); a.Feel(Feeling.Angry, 4f); }
                    if (b) { b.Act("no", 2.6f, false, "angry", 1.6f); b.Feel(Feeling.Angry, 3.4f); }
                    return;
                case Look.Panic:
                {
                    var why = e.causes.Length > 0 ? World.Ledger.Get(e.causes[0]) : null;
                    bool hat = why != null && why.IsIntervention && why.power == PowerType.Gust;
                    for (int i = 0; i < e.actors.Length; i++) { var v = Seen(e.actors, i); if (!v) continue; if (hat) v.ChaseHat(5f); v.Feel(hat ? Feeling.Shout : Feeling.Fright, 3f); }
                    return;
                }
            }
            switch (e.type)
            {
                case SimEventType.Trip: a?.Fall(e.id, fate); break;
                case SimEventType.Injury: if (a && !a.Acting) a.Fall(e.id, fate, true); break;
                case SimEventType.ItemFound: if (a) { a.Act("pick_up", 2.3f, fate, "victory", 1.8f); a.Feel(Feeling.Idea, 3f); } break;
                case SimEventType.Startled: if (a) { a.Act("cower", 2.2f, fate); a.Feel(Feeling.Fright, 2.6f); } break;
                case SimEventType.Meeting:
                    Pair(a, b, 6f);
                    if (a) { a.Act("greet", 4.4f, fate); a.Feel(Feeling.Talk, 3.6f); }
                    if (b) { b.Act("listen", 2.2f, fate, "greet", 3.8f); if (e.magnitude >= 2) b.Feel(Feeling.Talk, 4.6f); }
                    break;
                case SimEventType.Friendship:
                    Pair(a, b, 6f);
                    if (a) { a.Act("clap", 2f, fate, "cheer_one", 2.2f); a.Feel(Feeling.Laugh, 4f); }
                    if (b) { b.Act("cheer_one", 2.2f, fate, "clap", 2f); b.Feel(Feeling.Laugh, 4f); }
                    break;
                case SimEventType.Courtship:
                    Pair(a, b, 8f);
                    if (a) { a.Act("bow", 3.6f, fate, "victory", 1.8f); a.Feel(Feeling.Heart, 6f); }
                    if (b) { b.Act("listen", 2.4f, fate, "clap", 3f); b.Feel(Feeling.Heart, 6f); }
                    break;
                case SimEventType.Marriage:
                    Pair(a, b, 8f);
                    if (a) { a.Act("victory", 1.8f, fate, "dance_hip", 5f); a.Feel(Feeling.Heart, 8f); }
                    if (b) { b.Act("cheer", 1.8f, fate, "dance_hip", 5f); b.Feel(Feeling.Heart, 8f); }
                    if (e.hasPos) { _mayhem.Confetti(at + Vector3.up * 2f, 70); Onlookers(at, 18f, 14, v => { v.LookAt(at, 5f); v.Act("clap", 3.6f); }); }
                    break;
                case SimEventType.Birth: if (a) { a.Act("cheer", 3.2f, fate); a.Feel(Feeling.Heart, 6f); } if (b) b.Feel(Feeling.Heart, 6f); break;
                case SimEventType.Heroism:
                case SimEventType.Rescue:
                case SimEventType.Election:
                case SimEventType.Invention:
                case SimEventType.Celebration:
                    if (a) { a.Act("victory", 1.8f, fate, "cheer", 3.2f); a.Feel(e.type == SimEventType.Invention ? Feeling.Idea : Feeling.Star, 5f); }
                    if (e.hasPos && e.magnitude >= 3) _mayhem.Confetti(at + Vector3.up * 2f, 50);
                    if (e.hasPos) Onlookers(at, 14f, 10, v => { v.LookAt(at, 4f); v.Act("cheer_one", 3f); });
                    break;
                case SimEventType.Brawl:
                    Pair(a, b, 7f);
                    if (a) { a.Act("punch", 3.4f, fate, "angry", 1.6f); a.Feel(Feeling.Angry, 5f); }
                    if (b) { b.Act("hit", 0.5f, fate, "punch", 2.8f); b.Feel(Feeling.Angry, 5f); }
                    Onlookers(at, 12f, 8, v => { v.LookAt(at, 5f); v.Act("cheer_one", 3.2f); v.Feel(Feeling.Shout, 2.4f); });
                    break;
                case SimEventType.Rivalry:
                    Pair(a, b, 5f);
                    if (a) { a.Act("insult", 2.7f, fate, "arms_folded", 2f); a.Feel(Feeling.Angry, 4f); }
                    if (b) { b.Act("angry", 2.4f, fate, "arms_folded", 2f); b.Feel(Feeling.Angry, 4f); }
                    break;
                case SimEventType.Spark: if (a) { a.Act("wonder", 4.5f, fate, "victory", 1.8f); a.Feel(Feeling.Idea, 6f); } break;
                case SimEventType.Apprenticeship: if (a) { a.Act("bow", 3.4f, fate); a.Feel(Feeling.Idea, 4f); } break;
                case SimEventType.Theft: if (a) { a.Act("confused", 2.8f, fate, "cry", 2f); a.Feel(Feeling.Sad, 4.4f); } break;
                case SimEventType.Death: if (e.hasPos) Onlookers(at, 14f, 8, v => { v.LookAt(at, 6f); v.Act("cry", 4.5f); v.Feel(Feeling.Sad, 5f); }); break;
                case SimEventType.FireStarted: if (e.hasPos) Onlookers(at, 26f, 10, v => { v.LookAt(at, 2f); v.Feel(Feeling.Shout, 3f); }); break;
                case SimEventType.Strike:
                    if (!e.hasPos) break;
                    _mayhem.Confetti(at + Vector3.up * 2.2f, 80);
                    Ring(at, Palette.Fate * 1.3f, 14, true); Ring(at, Palette.Fate, 8);
                    break;
            }
        }

        /// <summary>
        /// A ring running out over the ground: here something has happened. Whoever did it with their own finger was looking
        /// there anyway, and a village full of rings is one nobody can see: only what matters gets one then, and a small one.
        /// </summary>
        void Ring(Vector3 at, Color c, float size, bool matters = false)
        {
            if (!ByHand) RippleFx.Spawn(at, c, size);
            else if (matters) RippleFx.Spawn(at, c * 0.8f, Mathf.Min(size * 0.4f, 7f));
        }

        public void OnSimEvent(SimEvent e)
        {
            ActOut(e);
            if (!e.hasPos) return;
            var p = TerrainBuilder.Ground(e.pos);
            if (GameSession.IsNews(e)) { Ring(p, Palette.FateCool, e.type == SimEventType.TownEvent ? 22 : 9, true); Burst(_sparkles, p + Vector3.up * 2f, 30); }
            switch (e.type)
            {
                case SimEventType.Intervention:
                {
                    // each power has its own colour and shape of impact
                    var col = e.power switch
                    {
                        PowerType.Gust => new Color(0.6f, 1.2f, 1.7f), PowerType.Distract => new Color(1.3f, 0.75f, 1.8f),
                        PowerType.Drop => new Color(0.9f, 0.9f, 1.1f), PowerType.Beckon => new Color(1.5f, 0.75f, 0.55f), PowerType.FrogRain => new Color(0.5f, 1.5f, 0.5f),
                        PowerType.DanceFever => new Color(1.6f, 0.6f, 1.4f), PowerType.ShootingStar => new Color(0.7f, 1.1f, 1.9f), _ => Palette.Fate
                    };
                    Ring(p, col, e.power == PowerType.Gust ? 16 : 10);
                    Ring(p, col * 0.7f, e.power == PowerType.Gust ? 9 : 5);
                    Burst(_sparkles, p + Vector3.up, 60);
                    if (e.power == PowerType.Nudge) Burst(_dust, p, 5);
                    if (World.IsMiracle(e.power)) { Ring(p, col, 26, true); Ring(p, col * 0.8f, 18); Burst(_sparkles, p + Vector3.up * 2f, 140); }
                    if (e.power == PowerType.Tremor) { Burst(_dust, p, 60); DebrisFx.Spawn(p + Vector3.up * 0.3f, Palette.Stone, 12, 6f); }
                    break;
                }
                case SimEventType.Prank:
                    Burst(_dust, p, 18);
                    Ring(p, Palette.Fate, 7);
                    break;
                case SimEventType.Tumble:
                    Burst(_dust, p, 7);
                    break;
                case SimEventType.Quarrel:
                    Burst(_dust, p, 8);
                    Ring(p, new Color(1.6f, 0.35f, 0.25f), 4);
                    break;
                case SimEventType.Mishap:
                case SimEventType.FoodLoss:
                    Burst(_dust, p, 14);
                    if (e.causes.Length > 0 || e.roots.Length > 0) Ring(p, Palette.FateCool, 5);
                    break;
                case SimEventType.Meeting:
                case SimEventType.Friendship:
                case SimEventType.Courtship:
                    Burst(_sparkles, p + Vector3.up * 1.6f, e.magnitude >= 2 ? 35 : 15);
                    if (e.roots.Length > 0) Ring(p, Palette.Fate, 5);
                    break;
                case SimEventType.Rivalry:
                case SimEventType.Brawl:
                    Burst(_dust, p, 8);
                    Ring(p, new Color(1.6f, 0.35f, 0.25f), 5);
                    break;
                case SimEventType.FireStarted:
                case SimEventType.FireSpread:
                    Burst(_dust, p, 20);
                    Ring(p, new Color(1.9f, 0.7f, 0.2f), 12, true);
                    break;
                case SimEventType.FireExtinguished:
                    Burst(_splash, p + Vector3.up * 1.5f, 120);
                    Burst(_dust, p + Vector3.up * 2, 10);
                    break;
                case SimEventType.ItemFound:
                    Burst(_sparkles, p + Vector3.up * 0.6f, 20);
                    break;
                case SimEventType.Trip:
                case SimEventType.ItemDropped:
                    Burst(_dust, p, 6);
                    break;
                case SimEventType.WellBroken:
                    Burst(_dust, p, 40);
                    Burst(_splash, p + Vector3.up, 220);
                    DebrisFx.Spawn(p + Vector3.up * 0.5f, Palette.Stone, 14, 5f);
                    break;
                case SimEventType.BuildingDestroyed:
                    Burst(_dust, p, 70);
                    DebrisFx.Spawn(p + Vector3.up * 2f, Palette.Timber, 22, 7f);
                    Ring(p, new Color(1.6f, 0.6f, 0.25f), 14);
                    break;
                case SimEventType.CartRoll:
                    Burst(_dust, p, 40);
                    DebrisFx.Spawn(p + Vector3.up * 0.6f, Palette.Wheat, 12, 4f);
                    break;
                case SimEventType.LightningStrike:
                    if (Atmosphere) Atmosphere.Flash(p);
                    break;
                case SimEventType.Construction:
                case SimEventType.Heroism:
                case SimEventType.Rescue:
                case SimEventType.Spark:
                case SimEventType.Apprenticeship:
                    Burst(_sparkles, p + Vector3.up * 1.5f, e.magnitude >= 3 ? 60 : 25);
                    if (e.magnitude >= 3) Ring(p, Palette.Fate, 7);
                    break;
                case SimEventType.Invention:
                case SimEventType.Election:
                case SimEventType.Marriage:
                case SimEventType.Birth:
                    Burst(_sparkles, p + Vector3.up * 2, 90);
                    Ring(p, e.roots.Length > 0 ? Palette.Fate : Palette.FateCool, 16);
                    break;
            }
        }


        /// <summary>What lies about whole after something else has brought it down.</summary>
        public System.Collections.Generic.List<Fallen> Lying(Prop p) => Toy(p.id)?.Lying(_mayhem.Rolled) ?? new System.Collections.Generic.List<Fallen>();
        /// <summary>A pebble, trinket, lantern or cart as it is drawn (null: it has not been drawn yet).</summary>
        public Transform Single(int id) => _props.TryGetValue(id, out var p) ? p.Body : null;
        /// <summary>Time has stood still until now, and in the next picture it goes on: whoever falls may fall.</summary>
        public void Wake() => _simSpeed = Mathf.Max(_simSpeed, 120);
        /// <summary>The toy that stands here as it is drawn (null: it has not been drawn yet).</summary>
        internal ToyView Toy(int id) => _toys.TryGetValue(id, out var t) ? t : null;
        public CitizenView Person(int id) => _citizens.TryGetValue(id, out var v) && v && v.Visible ? v : null;

        public void BurstMelon(Vector3 at) => _mayhem.Burst(at);
        /// <summary>Something catches the light for a moment.</summary>
        public void Glint(Vector3 at, float size) => _sparkles.Emit(new ParticleSystem.EmitParams { position = at, startSize = 0.55f * size, startLifetime = 0.8f, velocity = Vector3.up * 0.25f }, 1);
        public void Dust(Vector3 at, int n) => Burst(_dust, at, n);
        public void Splash(Vector3 at, int n)
        {
            Burst(_splash, at, n);
            RippleFx.Spawn(at, new Color(0.55f, 0.85f, 1.1f) * 0.8f, 2.5f + n * 0.03f);
        }
        /// <summary>Something loose comes past: pigeons go up, sheep and hens run.</summary>
        public void Startle(Vector3 at, float reach) { _pigeons.Scare(at, reach); _herd.Scare(at, reach); }

        /// <summary>A golden burst at a point (codex discoveries).</summary>
        public void Celebrate(Vector3 at)
        {
            var p = TerrainBuilder.Ground(at.x, at.z);
            Burst(_sparkles, p + Vector3.up * 2f, 170);
            RippleFx.Spawn(p, Palette.Fate, 18);
            RippleFx.Spawn(p, Palette.Fate * 0.6f, 9);
            _mayhem?.Confetti(p + Vector3.up * 2f, 50);
        }

        static void Burst(ParticleSystem ps, Vector3 at, int n)
        {
            if (!ps) return;
            ps.transform.position = at;
            ps.Emit(n);
        }

        public Vector3 PositionOf(PickKind kind, int id, double t)
        {
            switch (kind)
            {
                case PickKind.Citizen:
                    var c = World.GetCitizen(id);
                    if (c != null) return TerrainBuilder.Ground(World.PositionAt(c, t));
                    break;
                case PickKind.Building: var b = World.GetBuilding(id); if (b != null) return TerrainBuilder.Ground(b.pos); break;
                case PickKind.Prop: var p = World.GetProp(id); if (p != null) return TerrainBuilder.Ground(p.pos); break;
            }
            return Vector3.zero;
        }

        public bool CitizenVisible(int id) => _citizens.TryGetValue(id, out var v) && v && v.Visible;

        /// <summary>Nearest visible villager to a screen point that passes the filter, within a pixel radius.</summary>
        public bool SnapCitizen(Camera cam, Vector2 screen, float radiusPx, Func<Citizen, bool> valid, out int id, out Vector3 at)
        {
            id = -1; at = default; float best = radiusPx;
            foreach (var kv in _citizens)
            {
                if (!kv.Value || !kv.Value.Visible) continue;
                var c = World.GetCitizen(kv.Key);
                if (c == null || !valid(c)) continue;
                var wp = kv.Value.transform.position + Vector3.up * 0.8f * kv.Value.transform.localScale.y;
                var sp = cam.WorldToScreenPoint(wp);
                if (sp.z < 0) continue;
                float d = Vector2.Distance(screen, new Vector2(sp.x, sp.y));
                if (d < best) { best = d; id = kv.Key; at = kv.Value.transform.position; }
            }
            return id >= 0;
        }

        /// <summary>Screen-space picking: nearest villager / prop within reach, else the building or ground under the cursor.</summary>
        public PickResult Pick(Camera cam, Vector2 screen, double t, bool propsFirst, float radiusPx)
        {
            var best = new PickResult { kind = PickKind.None, screenDistance = float.MaxValue };
            void Consider(PickKind k, int id, Vector3 world, float bias)
            {
                var sp = cam.WorldToScreenPoint(world);
                if (sp.z < 0) return;
                float d = Vector2.Distance(screen, new Vector2(sp.x, sp.y)) - bias;
                if (d < radiusPx && d < best.screenDistance) best = new PickResult { kind = k, id = id, point = world, screenDistance = d };
            }
            foreach (var kv in _citizens)
                if (kv.Value && kv.Value.Visible) Consider(PickKind.Citizen, kv.Key, kv.Value.transform.position + Vector3.up * 0.8f * kv.Value.transform.localScale.y, propsFirst ? -6 : 4);
            foreach (var p in World.Props)
            {
                if (!p.active || p.type == PropType.CrowNest) continue;
                var pos = p.type == PropType.Cart ? World.CartPosition(t) : p.pos;
                float lift = p.type == PropType.Lantern ? 2.4f : 0.3f;
                if (p.type == PropType.Lantern && p.state != 0) lift = 0.2f;
                bool toy = World.IsToy(p.type);
                if (toy) lift = ToyView.Lift(p.type);
                Consider(PickKind.Prop, p.id, TerrainBuilder.Ground(pos) + Vector3.up * lift, propsFirst ? (toy ? 22 : 10) : 2);
            }
            if (best.kind != PickKind.None) return best;
            if (TerrainBuilder.Raycast(cam.ScreenPointToRay(screen), out var hit))
            {
                var hp = new Vec2(hit.x, hit.z);
                foreach (var b in World.Buildings)
                {
                    if (b.destroyed && b.buildProgress <= 0) continue;
                    var local = hp - b.pos;
                    float cs = Mathf.Cos(-b.rotation), sn = Mathf.Sin(-b.rotation);
                    float lx = local.x * cs - local.z * sn, lz = local.x * sn + local.z * cs;
                    if (Mathf.Abs(lx) < b.size.x * 0.6f + 0.5f && Mathf.Abs(lz) < b.size.z * 0.6f + 0.5f)
                        return new PickResult { kind = PickKind.Building, id = b.id, point = hit };
                }
                return new PickResult { kind = PickKind.Ground, id = -1, point = hit };
            }
            return best;
        }

#if UNITY_EDITOR
        /// <summary>To try out ground colours and lamps while the game runs.</summary>
        public void Repaint() { TerrainBuilder.Repaint(World, _static); _map.Again(); }
#endif

        public void SetQuality(float q)
        {
            Quality = q;
            if (Foliage != null) { Foliage.DrawGrass = q >= 0.5f; Foliage.Density = q; }
            CitizenView.DetailDistance = q < 0.6f ? 36f : q < 0.9f ? 52f : 75f;
            CitizenView.BlobShadows = q < 0.9f;   // real shadows are soft and coarse at these settings: a round one keeps feet on the ground
        }

        // ==================================================================== nested views

        sealed class BuildingView
        {
            readonly Building _b;
            readonly GameObject _go;
            readonly MeshFilter _mf;
            readonly MeshRenderer _mr;
            Transform _spinner; Vector3 _spinAxis;
            GameObject _scaffold, _ruin;
            ParticleSystem _smoke;
            Vector3 _chimney;
            string _key = "";
            float _height;
            static Material[] _mats;

            public BuildingView(Building b, Transform parent)
            {
                _b = b;
                _go = new GameObject($"B_{b.type}_{b.id}");
                _go.transform.SetParent(parent, false);
                float y = float.MaxValue;
                float hx = b.size.x * 0.45f, hz = b.size.z * 0.45f;
                float cs = Mathf.Cos(b.rotation), sn = Mathf.Sin(b.rotation);
                foreach (var (dx, dz) in new[] { (0f, 0f), (hx, hz), (-hx, hz), (hx, -hz), (-hx, -hz) })
                    y = Mathf.Min(y, TerrainBuilder.Height(b.pos.x + dx * cs - dz * sn, b.pos.z + dx * sn + dz * cs));
                _go.transform.position = new Vector3(b.pos.x, y - 0.05f, b.pos.z);
                _go.transform.rotation = Quaternion.Euler(0, 90 - b.rotation * Mathf.Rad2Deg, 0);
                _mf = _go.AddComponent<MeshFilter>();
                _mr = _go.AddComponent<MeshRenderer>();
                _mats ??= new[]
                {
                    Mats.Stylized("building", rim: 0.18f, wrap: 0.22f, gloss: 0.04f, detail: 1),
                    Mats.Emissive("windows", Palette.WindowGlow * 2.6f, 1f),
                    Mats.Emissive("hot", new Color(2.6f, 1.0f, 0.3f), 0f),
                };
                _mr.sharedMaterials = _mats;
            }

            // a map of how high it is, one number for each patch this wide (metres); drawn up when somebody first asks
            const float Patch = 0.3f;
            float[] _tops; int _wide, _deep; Vector2 _corner;

            /// <summary>How high it is here (the lowest number there is: it doesn't reach this far).</summary>
            public float Top(float x, float z)
            {
                float dx = x - _b.pos.x, dz = z - _b.pos.z, far = Mathf.Max(_b.size.x, _b.size.z) * 0.75f + 4;
                if (dx * dx + dz * dz > far * far || !_mr.enabled || !_mf.sharedMesh) return float.MinValue;
                if (_tops == null) Survey(_mf.sharedMesh);
                var at = _go.transform.position;
                var p = _go.transform.InverseTransformPoint(new Vector3(x, at.y, z));
                int i = Mathf.FloorToInt((p.x - _corner.x) / Patch), j = Mathf.FloorToInt((p.z - _corner.y) / Patch);
                if (i < 0 || j < 0 || i >= _wide || j >= _deep) return float.MinValue;
                float high = _tops[j * _wide + i];
                return high == float.MinValue ? high : at.y + high * _go.transform.localScale.y;
            }

            void Survey(Mesh mesh)
            {
                var size = mesh.bounds;
                _corner = new Vector2(size.min.x, size.min.z);
                _wide = Mathf.CeilToInt(size.size.x / Patch) + 1; _deep = Mathf.CeilToInt(size.size.z / Patch) + 1;
                _tops = new float[_wide * _deep];
                for (int i = 0; i < _tops.Length; i++) _tops[i] = float.MinValue;
                var v = mesh.vertices; var t = mesh.triangles;
                int I(float x) => Mathf.Clamp(Mathf.FloorToInt((x - _corner.x) / Patch), 0, _wide - 1);
                int J(float z) => Mathf.Clamp(Mathf.FloorToInt((z - _corner.y) / Patch), 0, _deep - 1);
                for (int k = 0; k + 2 < t.Length; k += 3)
                {
                    Vector3 a = v[t[k]], b = v[t[k + 1]], c = v[t[k + 2]];
                    float det = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                    if (Mathf.Abs(det) < 1e-5f) continue;      // a wall is a line from above
                    int i0 = I(Mathf.Min(a.x, Mathf.Min(b.x, c.x))), i1 = I(Mathf.Max(a.x, Mathf.Max(b.x, c.x)));
                    int j0 = J(Mathf.Min(a.z, Mathf.Min(b.z, c.z))), j1 = J(Mathf.Max(a.z, Mathf.Max(b.z, c.z)));
                    for (int j = j0; j <= j1; j++)
                        for (int i = i0; i <= i1; i++)
                        {
                            float x = _corner.x + (i + 0.5f) * Patch, z = _corner.y + (j + 0.5f) * Patch;
                            float p = ((b.z - c.z) * (x - c.x) + (c.x - b.x) * (z - c.z)) / det, q = ((c.z - a.z) * (x - c.x) + (a.x - c.x) * (z - c.z)) / det, r = 1 - p - q;
                            if (p < -0.001f || q < -0.001f || r < -0.001f) continue;
                            int n = j * _wide + i;
                            _tops[n] = Mathf.Max(_tops[n], p * a.y + q * b.y + r * c.y);
                        }
                }
            }

            public void Tick(World w, double t, float dt, float night)
            {
                var b = _b;
                bool hidden = b.destroyed && b.type != BuildingType.Haystack;
                bool ash = b.destroyed && b.type == BuildingType.Haystack;
                int progressBucket = b.buildProgress >= 1 ? 10 : Mathf.FloorToInt(b.buildProgress * 10);
                string key = $"{b.tier}|{hidden}|{ash}|{progressBucket}";
                if (key != _key)
                {
                    _key = key;
                    var r = BuildingFactory.Build(b);
                    _mf.sharedMesh = r.mesh;
                    _tops = null;
                    _height = r.height;
                    _chimney = r.chimney;
                    if (_spinner) UnityEngine.Object.Destroy(_spinner.gameObject);
                    if (r.spinner != null)
                    {
                        var sg = new GameObject("Spinner");
                        sg.transform.SetParent(_go.transform, false);
                        sg.transform.localPosition = r.spinnerPos;
                        sg.AddComponent<MeshFilter>().sharedMesh = r.spinner;
                        sg.AddComponent<MeshRenderer>().sharedMaterial = _mats[0];
                        _spinner = sg.transform;
                        _spinAxis = r.spinnerAxis == Vector3.right ? Vector3.right : Vector3.forward;   // a water wheel, or sails
                    }
                    if (_smoke == null && r.chimney != Vector3.zero)
                    {
                        _smoke = Fx.Make(_go.transform, "Chimney", Fx.ChimneyCfg, r.chimney);
                        Fx.SetRate(_smoke, 0);
                    }
                    bool building = b.buildProgress < 1 && !b.destroyed;
                    _mr.enabled = !hidden && !ash;
                    // sails and wheels belong to a finished, visible building (not one still to be invented, burnt, or on scaffolding)
                    if (_spinner) _spinner.gameObject.SetActive(!hidden && !ash && !building);
                    _go.transform.localScale = new Vector3(1, building ? Mathf.Max(0.12f, b.buildProgress) : 1, 1);
                    if (_scaffold) UnityEngine.Object.Destroy(_scaffold);
                    if (building)
                    {
                        _scaffold = new GameObject("Scaffold");
                        _scaffold.transform.SetParent(_go.transform.parent, false);
                        _scaffold.transform.SetPositionAndRotation(_go.transform.position, _go.transform.rotation);
                        _scaffold.AddComponent<MeshFilter>().sharedMesh = BuildingFactory.Scaffold(b, Mathf.Max(3, _height * 0.8f));
                        _scaffold.AddComponent<MeshRenderer>().sharedMaterial = _mats[0];
                    }
                    if (_ruin) UnityEngine.Object.Destroy(_ruin);
                    if (ash)
                    {
                        _ruin = new GameObject("Ash");
                        _ruin.transform.SetParent(_go.transform.parent, false);
                        _ruin.transform.SetPositionAndRotation(_go.transform.position, _go.transform.rotation);
                        _ruin.AddComponent<MeshFilter>().sharedMesh = BuildingFactory.Ruin(b);
                        _ruin.AddComponent<MeshRenderer>().sharedMaterial = _mats[0];
                    }
                    if (hidden && _smoke) Fx.SetRate(_smoke, 0);
                }
                if (!b.Complete) { if (_smoke) Fx.SetRate(_smoke, 0); return; }

                if (_spinner)
                {
                    float speed = b.type == BuildingType.Mill ? 40 : 25 * (0.4f + w.WindStrength);
                    _spinner.Rotate(_spinAxis, speed * dt, Space.Self);
                }
                if (_smoke)
                {
                    double h = SimTime.HourOfDay(t);
                    bool winter = SimTime.SeasonOf((long)t) == Season.Winter;
                    bool on = b.type switch
                    {
                        BuildingType.Forge => h >= 8 && h < 17,
                        BuildingType.Tavern => h >= 10 && h < 23,
                        _ => (h >= 6 && h < 8.5) || (h >= 11 && h < 13) || (h >= 17 && h < 22.5) || (winter && h >= 6 && h < 22.5)
                    };
                    // a lit hearth smokes properly; an idle one still breathes a thin wisp by day
                    Fx.SetRate(_smoke, on ? (b.type == BuildingType.Forge ? 8 : 3.6f) : (h >= 7 && h < 21 ? 0.6f : 0));
                }
            }
        }

        sealed class PropView
        {
            readonly GameObject _go;
            readonly Light _light;
            readonly ParticleSystem _glint;
            readonly Transform _wheelA, _wheelB;
            float _spin;
            Quaternion? _turn;       // as the player left it
            static Mesh _pebble, _lantern, _cart, _wheel;

            public PropView(Prop p, Transform parent)
            {
                _go = new GameObject($"P_{p.type}_{p.id}");
                _go.transform.SetParent(parent, false);
                var mf = _go.AddComponent<MeshFilter>();
                var mr = _go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = Mats.Stylized("props", rim: 0.3f);
                switch (p.type)
                {
                    case PropType.Pebble:
                        if (_pebble == null)
                        {
                            // a round, pale one with a white vein right through it, so that one sees it roll
                            var k = new MeshKit(); float r = Make.Of(LooseKind.Pebble).radius;
                            k.Blob(Vector3.zero, new Vector3(r * 1.03f, r * 0.94f, r), new Color(0.70f, 0.67f, 0.63f), 11, 0.1f, 2);
                            k.M = Matrix4x4.TRS(Vector3.zero, Quaternion.Euler(24, 0, 31), Vector3.one);
                            k.Blob(Vector3.zero, new Vector3(r * 1.06f, r * 0.2f, r * 1.06f), new Color(0.97f, 0.95f, 0.90f), 5, 0.05f, 2);
                            k.M = Matrix4x4.TRS(new Vector3(0, r * 0.62f, r * 0.42f), Quaternion.Euler(34, 0, 0), Vector3.one);
                            k.Blob(Vector3.zero, new Vector3(r * 0.36f, r * 0.2f, r * 0.30f), new Color(0.52f, 0.49f, 0.47f), 3, 0.1f, 1);
                            k.M = Matrix4x4.identity;
                            _pebble = k.ToMesh("Pebble");
                        }
                        mf.sharedMesh = _pebble;
                        break;
                    case PropType.Lantern:
                        if (_lantern == null)
                        {
                            var k = new MeshKit();
                            k.Box(new Vector3(0, 0, 0), new Vector3(0.32f, 0.42f, 0.32f), Palette.Iron);
                            k.Sub(1);
                            k.Box(new Vector3(0, 0, 0), new Vector3(0.26f, 0.32f, 0.36f), Palette.WindowGlow);
                            k.Box(new Vector3(0, 0, 0), new Vector3(0.36f, 0.32f, 0.26f), Palette.WindowGlow);
                            k.Sub(0);
                            k.Pyramid(new Vector3(0, 0.21f, 0), 0.38f, 0.22f, Palette.Iron);
                            _lantern = k.ToMesh("Lantern");
                        }
                        mf.sharedMesh = _lantern;
                        mr.sharedMaterials = new[] { Mats.Stylized("props", rim: 0.3f), Mats.Emissive("lanternGlow", Palette.WindowGlow * 3f, 1f) };
                        _light = Fx.PointLight(_go.transform, new Color(1f, 0.7f, 0.35f), 9, 0, Vector3.zero);
                        break;
                    case PropType.Cart:
                        if (_cart == null)
                        {
                            var k = new MeshKit();
                            k.Box(new Vector3(0, 0.75f, 0), new Vector3(1.5f, 0.15f, 2.6f), Palette.Timber * 1.3f);
                            k.Box(new Vector3(0.7f, 1.05f, 0), new Vector3(0.1f, 0.5f, 2.6f), Palette.Timber * 1.2f);
                            k.Box(new Vector3(-0.7f, 1.05f, 0), new Vector3(0.1f, 0.5f, 2.6f), Palette.Timber * 1.2f);
                            k.Blob(new Vector3(0, 1.35f, 0), new Vector3(0.75f, 0.55f, 1.25f), Palette.Thatch, 4, 0.15f, 1);
                            k.Box(new Vector3(0, 0.6f, 1.9f), new Vector3(0.08f, 0.08f, 1.6f), Palette.Timber);
                            _cart = k.ToMesh("Cart");
                            var wk = new MeshKit();
                            wk.M = Matrix4x4.TRS(Vector3.zero, Quaternion.Euler(0, 0, 90), Vector3.one);
                            wk.Cylinder(new Vector3(0, -0.06f, 0), 0.5f, 0.12f, 10, Palette.Timber);
                            _wheel = wk.ToMesh("Wheel");
                        }
                        mf.sharedMesh = _cart;
                        _wheelA = Wheel(new Vector3(0.82f, 0.5f, -0.6f));
                        _wheelB = Wheel(new Vector3(-0.82f, 0.5f, -0.6f));
                        break;
                    case PropType.GroundItem:
                        mf.sharedMesh = ItemMesh(p.item);
                        var gc = Fx.GlimmerCfg; gc.rate = 4; gc.radius = 0.15f; gc.size0 = 0.06f; gc.size1 = 0.14f; gc.c0 = new Color(1.8f, 1.6f, 1.0f, 1);
                        _glint = Fx.Make(_go.transform, "Glint", gc, Vector3.up * 0.25f);
                        break;
                }
            }

            public Transform Body => _go.transform;

            Transform Wheel(Vector3 at)
            {
                var g = new GameObject("Wheel");
                g.transform.SetParent(_go.transform, false);
                g.transform.localPosition = at;
                g.AddComponent<MeshFilter>().sharedMesh = _wheel;
                g.AddComponent<MeshRenderer>().sharedMaterial = Mats.Stylized("props", rim: 0.3f);
                return g.transform;
            }

            public static Mesh ItemMesh(ItemType t)
            {
                var k = new MeshKit();
                switch (t)
                {
                    case ItemType.Gear:
                        k.Cylinder(Vector3.zero, 0.22f, 0.06f, 10, Palette.Brass);
                        for (int i = 0; i < 10; i++) { float a = i * Mathf.PI / 5; k.Box(new Vector3(Mathf.Cos(a) * 0.26f, 0.03f, Mathf.Sin(a) * 0.26f), new Vector3(0.07f, 0.06f, 0.07f), Palette.Brass); }
                        break;
                    case ItemType.Lens: k.Cylinder(Vector3.zero, 0.2f, 0.04f, 12, new Color(0.75f, 0.92f, 1f)); k.Cylinder(Vector3.zero, 0.23f, 0.03f, 12, Palette.Brass); break;
                    case ItemType.Book: k.Box(new Vector3(0, 0.05f, 0), new Vector3(0.36f, 0.1f, 0.48f), new Color(0.45f, 0.2f, 0.18f)); k.Box(new Vector3(0.01f, 0.05f, 0), new Vector3(0.34f, 0.08f, 0.44f), Palette.Plaster); break;
                    case ItemType.Coin: k.Cylinder(Vector3.zero, 0.14f, 0.03f, 10, new Color(0.85f, 0.87f, 0.9f)); break;
                    case ItemType.Basket:
                        k.Cylinder(Vector3.zero, 0.34f, 0.26f, 10, new Color(0.62f, 0.44f, 0.22f));
                        for (int i = 0; i < 6; i++) { float a = i * Mathf.PI / 3; k.Box(new Vector3(Mathf.Cos(a) * 0.16f, 0.3f, Mathf.Sin(a) * 0.16f), new Vector3(0.14f, 0.12f, 0.14f), new Color(0.78f, 0.12f, 0.1f)); }
                        for (int i = 0; i < 4; i++) { float a = i * 1.7f + 0.4f; k.Box(new Vector3(Mathf.Cos(a) * 0.75f, 0.06f, Mathf.Sin(a) * 0.6f), new Vector3(0.13f, 0.12f, 0.13f), new Color(0.82f, 0.16f, 0.1f)); }
                        break;
                    case ItemType.Key: k.Box(new Vector3(0, 0.03f, 0), new Vector3(0.06f, 0.05f, 0.4f), Palette.Iron); k.Cylinder(new Vector3(0, 0, 0.22f), 0.08f, 0.05f, 8, Palette.Iron); break;
                    default: k.Box(new Vector3(0, 0.03f, 0), new Vector3(0.06f, 0.02f, 0.4f), new Color(0.1f, 0.1f, 0.12f)); break;
                }
                return k.ToMesh("Item");
            }

            /// <param name="loose">Where it is while the player has it, or while it still rolls (null: it lies where the village says).</param>
            public void Tick(World w, Prop p, double t, float dt, float night, bool selected, Body loose)
            {
                bool show = p.active && !(p.type == PropType.Lantern && (p.state == 2 || (p.state > World.ByHand && loose == null)));
                if (_go.activeSelf != show) _go.SetActive(show);
                if (!show) return;
                var g = TerrainBuilder.Ground(p.type == PropType.Cart ? w.CartPosition(t) : p.pos);
                if (loose != null) { _turn = loose.turn; g = new Vector3(loose.at.x, loose.at.y - loose.Make.radius, loose.at.z); }
                switch (p.type)
                {
                    case PropType.Pebble:
                        _go.transform.position = g + Vector3.up * Make.Of(LooseKind.Pebble).radius * 0.94f;
                        _go.transform.rotation = _turn ?? Quaternion.Euler(p.id * 31, p.id * 47, p.id * 73);
                        _go.transform.localScale = Vector3.one * (selected ? 1.25f : 1f);
                        if (CitizenView.BlobShadows) CitizenView.Sprites?.Shadow(TerrainBuilder.Ground(g.x, g.z), 0.36f, 0.40f);
                        break;
                    case PropType.Lantern:
                        if (loose != null) { _go.transform.position = loose.at; _go.transform.rotation = loose.turn; }
                        else if (p.state == 0) { _go.transform.position = g + Vector3.up * 2.35f; _go.transform.rotation = Quaternion.Euler(Mathf.Sin(Time.time * 1.3f) * 3, 0, 0); }
                        else { _go.transform.position = g + new Vector3(0.3f, 0.15f, 0.2f); _go.transform.rotation = Quaternion.Euler(80, 30, 0); }
                        double h = SimTime.HourOfDay(t);
                        bool lit = (h >= 18 || h < 1) && (p.state == 0 || loose != null);
                        // on the ground, still burning: the oil runs out of it
                        bool burns = loose == null && p.state == 1 && (h >= 18 || h < 1) && t - p.placedTime < 6 * SimTime.Minute;
                        if (_light) _light.intensity = lit ? 2.2f + Mathf.Sin(Time.time * 9) * 0.15f : burns ? 3f + Mathf.Sin(Time.time * 23) * 0.9f : 0;
                        break;
                    case PropType.Cart:
                    {
                        _go.transform.position = g;
                        var dir = new Vector3(VillageLayout.CartEnd.x - VillageLayout.CartStart.x, 0, VillageLayout.CartEnd.z - VillageLayout.CartStart.z);
                        float tilt = p.state == 2 ? 14 : 0;
                        if (w.Cart != null || (loose == null && Vec2.Distance(p.pos, p.originalPos) < 0.5f)) _turn = null;   // back in its place
                        _go.transform.rotation = (_turn ?? Quaternion.LookRotation(dir)) * Quaternion.Euler(-tilt, 0, tilt * 0.5f);
                        if (loose != null) _spin = loose.spin;
                        else if (w.Cart != null && !w.Cart.done) _spin += dt * 600;
                        if (_wheelA) _wheelA.localRotation = Quaternion.Euler(_spin, 0, 0);
                        if (_wheelB) _wheelB.localRotation = Quaternion.Euler(_spin, 0, 0);
                        break;
                    }
                    case PropType.GroundItem:
                        _go.transform.position = g + Vector3.up * (loose != null ? loose.Make.radius : 0.04f);
                        _go.transform.rotation = loose != null ? loose.turn : Quaternion.Euler(0, (float)(t * 0.01) % 360, 0);
                        break;
                }
            }
        }

        sealed class FireView
        {
            readonly GameObject _root;
            readonly ParticleSystem _flames, _smoke, _embers;
            readonly Light _light;
            float _fade = 1;
            public bool Done => _fade <= 0;

            public FireView(Fire f, Building b, Transform parent)
            {
                _root = new GameObject("Fire" + f.id);
                _root.transform.SetParent(parent, false);
                float h = b != null && b.type == BuildingType.Haystack ? 1.5f : 2.5f;
                _root.transform.position = TerrainBuilder.Ground(f.pos) + Vector3.up * h;
                float size = b != null ? Mathf.Max(b.size.x, b.size.z) * 0.35f : 1.5f;
                var fc = Fx.FlameCfg; fc.radius = size; _flames = Fx.Make(_root.transform, "Flames", fc);
                var sc = Fx.SmokeCfg; sc.radius = size; _smoke = Fx.Make(_root.transform, "Smoke", sc, Vector3.up * 2);
                var ec = Fx.EmberCfg; ec.radius = size; _embers = Fx.Make(_root.transform, "Embers", ec);
                _light = Fx.PointLight(_root.transform, new Color(1f, 0.55f, 0.2f), 30, 0, Vector3.up);
                // the moment it catches: a gout of embers
                _embers.Emit(90);
            }

            public void Tick(Fire f, float dt)
            {
                float k = f.active ? Mathf.Clamp01(f.intensity + 0.15f) : 0;
                if (!f.active) _fade -= dt * 0.3f;
                Fx.SetRate(_flames, 110 * k);
                Fx.SetRate(_embers, 55 * k);
                Fx.SetRate(_smoke, f.active ? 6 + 14 * k : 4 * _fade);
                _light.intensity = (5f + Mathf.PerlinNoise(Time.time * 6, 0) * 3.5f) * k; // the fire lights up the whole lane
            }

            public void Dispose() { if (_root) UnityEngine.Object.Destroy(_root); }
        }
    }
}
