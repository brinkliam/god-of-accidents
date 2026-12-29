using System;
using System.Collections.Generic;
using GOA.Sim;
using UnityEngine;

namespace GOA.Game
{
    public enum LooseKind { Pebble, Barrel, Melon, Cloth, Hive, Sign, Lantern, Trinket, Cart }

    /// <summary>What a thing is like to hold, to push and to throw.</summary>
    public sealed class Make
    {
        /// <summary>Half as high as it is thick, and how close to it somebody has to stand to be hit.</summary>
        public float radius, reach;
        /// <summary>How high above the ground it is carried (0: it stays on the ground, and is rolled).</summary>
        public float carry;
        /// <summary>How hard the finger can pull at it, and how fast it can get: what is heavy lags behind.</summary>
        public float pull, top;
        /// <summary>What is left of its speed after a wall, and after the ground.</summary>
        public float wall, bounce;
        /// <summary>How much the ground slows it down: 1 is a pebble.</summary>
        public float drag;
        /// <summary>How steeply it is thrown, and how much the air slows it down.</summary>
        public float loft, air;
        /// <summary>It comes down no faster than this (washing).</summary>
        public float sink = 60;
        /// <summary>It is over with it the first time it comes down (melons, the hive, the lantern).</summary>
        public bool breaks;
        /// <summary>It skips over water, when it is fast enough.</summary>
        public bool skips;
        /// <summary>What it loses when it runs into somebody.</summary>
        public float loses = 0.25f;
        /// <summary>How much of a push it takes to move it: 1 is a pebble.</summary>
        public float heavy = 1;
        /// <summary>A hand can lift it over a house.</summary>
        public bool Light => heavy < 5;

        static readonly Make[] All =
        {
            new Make { radius = 0.34f, reach = 0.66f, pull = 95, top = 27, wall = 0.55f, bounce = 0.4f, drag = 1f, loft = 0.02f, skips = true },
            new Make { radius = 0.45f, reach = 0.95f, pull = 46, top = 21, wall = 0.42f, bounce = 0.35f, drag = 0.8f, loft = 0.05f, loses = 0.12f, heavy = 2.2f },
            new Make { radius = 0.28f, reach = 0.75f, carry = 2.3f, pull = 80, top = 25, wall = 0.3f, bounce = 0.3f, drag = 1.3f, loft = 0.26f, air = 0.05f, breaks = true },
            new Make { radius = 0.35f, reach = 1.15f, carry = 2.5f, pull = 70, top = 19, wall = 0.1f, bounce = 0, drag = 5f, loft = 0.34f, air = 0.75f, sink = 3.4f },
            new Make { radius = 0.45f, reach = 0.95f, carry = 2.4f, pull = 58, top = 21, wall = 0.3f, bounce = 0.2f, drag = 2f, loft = 0.28f, air = 0.05f, breaks = true },
            new Make { radius = 0.42f, reach = 1.0f, carry = 2.3f, pull = 70, top = 24, wall = 0.45f, bounce = 0.35f, drag = 1.7f, loft = 0.17f, air = 0.1f },
            new Make { radius = 0.24f, reach = 0.7f, carry = 2.2f, pull = 80, top = 23, wall = 0.4f, bounce = 0.3f, drag = 2f, loft = 0.26f, air = 0.05f, breaks = true, heavy = 0.6f },
            new Make { radius = 0.18f, reach = 0.6f, carry = 1.9f, pull = 95, top = 25, wall = 0.5f, bounce = 0.45f, drag = 1.6f, loft = 0.26f, air = 0.05f, heavy = 0.5f },
            new Make { radius = 1.25f, reach = 1.9f, pull = 21, top = 16, wall = 0.3f, bounce = 0, drag = 0.42f, loses = 0.05f, heavy = 12 },
        };

        public static Make Of(LooseKind k) => All[(int)k];

        /// <summary>What is loose about this prop once it has been taken from its place.</summary>
        public static LooseKind KindOf(PropType t) => t switch
        {
            PropType.Pebble => LooseKind.Pebble, PropType.Barrels => LooseKind.Barrel, PropType.MelonStall => LooseKind.Melon, PropType.Laundry => LooseKind.Cloth,
            PropType.Beehive => LooseKind.Hive, PropType.ShopSign => LooseKind.Sign, PropType.Lantern => LooseKind.Lantern, PropType.Cart => LooseKind.Cart, _ => LooseKind.Trinket,
        };
    }

    /// <summary>What happened to a loose thing during a moment.</summary>
    [Flags] public enum Met { Nothing = 0, Wall = 1, Tree = 2, Ground = 4, Skip = 8, Water = 16, Ashore = 32, Still = 64, Roof = 128 }

    /// <summary>Something that is loose: in the player's hand, in the air, rolling, or about to lie still.</summary>
    public sealed class Body
    {
        public readonly LooseKind Kind;
        public readonly Make Make;
        /// <summary>The middle of it, and how fast it goes.</summary>
        public Vector3 at, v;
        /// <summary>Held: where the finger wants it to be (on the ground: how high it hangs there is its own business).</summary>
        public bool held; public Vector3 goal;
        /// <summary>Held: no lower than this, because the finger is on a house.</summary>
        public float over = float.MinValue;
        /// <summary>Held: how high it goes up a wall because the finger is past that house already, and for how much longer.</summary>
        public float climb, climbing;
        /// <summary>For how many seconds it has been on a roof.</summary>
        public float perched;
        public bool flying, still;
        /// <summary>Seconds that it is still under water.</summary>
        public float under;
        /// <summary>Metres it has gone over the ground since it was let go, and how often it has skipped on the water.</summary>
        public float gone; public int skips;
        /// <summary>How hard it hit whatever it hit last, and from which side.</summary>
        public float blow; public Vector3 face; public int wall = -1;
        /// <summary>How it is turned. Round things roll; flat ones spin.</summary>
        public Quaternion turn = Quaternion.identity;
        public float spin, yaw;

        public Body(LooseKind kind, Vector3 from) { Kind = kind; Make = Make.Of(kind); at = from; goal = from; }

        public float Speed => new Vector2(v.x, v.z).magnitude;
    }

    /// <summary>
    /// The ground, the walls and the water, and how loose things move over them. Real time, the player's: how many village
    /// minutes go by meanwhile makes no difference. It knows nothing of the hand or the picture, so it can be tried out by itself.
    /// </summary>
    public sealed class Roller
    {
        public const float Gravity = 15f;
        const float Step = 1 / 90f;

        struct Box { public int id; public float x, z, cs, sn, hx, hz, far; }

        readonly World _w;
        readonly Func<Vector3, float> _roof;
        /// <summary>The nearest tree trunk: how far away its bark is (a large number: there is none near), and where it stands.</summary>
        public Func<Vector3, (float, Vector3)> Trunk = _ => (999, default);
        readonly List<Box> _boxes = new List<Box>();
        TerrainBuilder.Paint _paint;
        int _seen = -1; float _checked = -1;

        /// <param name="roof">How high whatever is built here really reaches, porches and awnings too (the lowest number there is where there is none).</param>
        public Roller(World w, Func<Vector3, float> roof = null) { _w = w; _roof = roof ?? (_ => float.MinValue); Look(); }

        /// <summary>What stands where: looked at again when something has been built or has burnt down.</summary>
        public void Look()
        {
            int stands = _w.Buildings.Count;
            foreach (var b in _w.Buildings) stands = stands * 31 + (World.IsWall(b) ? 1 : 0);
            if (stands == _seen) return;
            _seen = stands;
            _paint = TerrainBuilder.BuildPaint(_w);
            _boxes.Clear();
            foreach (var b in _w.Buildings)
            {
                if (!World.IsWall(b)) continue;
                // the square under the market's awnings is open: only the counters themselves stand in the way
                float inset = b.type == BuildingType.Market ? 1.1f : 0;
                float hx = Mathf.Max(0.3f, b.size.x / 2 - inset), hz = Mathf.Max(0.3f, b.size.z / 2 - inset);
                _boxes.Add(new Box { id = b.id, x = b.pos.x, z = b.pos.z, cs = Mathf.Cos(b.rotation), sn = Mathf.Sin(b.rotation), hx = hx, hz = hz, far = Mathf.Sqrt(hx * hx + hz * hz) });
            }
        }

        // ------------------------------------------------------------------ the ground

        /// <summary>What lies on the ground here lies at this height: on the earth, or on the planks of the bridge.</summary>
        public static float Floor(float x, float z) => TerrainBuilder.Floor(x, z);

        /// <summary>The river, its pool and the lake. (Low ground alone proves nothing: the square lies lower than the river does.)</summary>
        public static bool IsWater(float x, float z)
        {
            if (VillageLayout.OnBridge(new Vec2(x, z))) return false;
            if (Mathf.Abs(x - VillageLayout.RiverX(z)) < VillageLayout.RiverHalfWidth + 5.5f) return TerrainBuilder.Height(x, z) < TerrainBuilder.RiverSurface(z) - 0.12f;
            return Vec2.Distance(new Vec2(x, z), VillageLayout.LakeCenter) < VillageLayout.LakeRadius + 16 && TerrainBuilder.Height(x, z) < TerrainBuilder.WaterLevel - 0.12f;
        }

        /// <summary>How much the ground slows down whatever rolls over it: lanes are beaten hard, ploughed land swallows everything.</summary>
        float Rough(float x, float z)
        {
            if (VillageLayout.OnBridge(new Vec2(x, z))) return 2.2f;
            if (TerrainBuilder.InField(_paint, x, z, out var f, out _, out _)) return f.center.x == VillageLayout.Pasture.center.x && f.center.z == VillageLayout.Pasture.center.z ? 5f : 9f;
            float road = TerrainBuilder.RoadDistance(_paint, x, z);
            // the square and the market are trodden flat all over
            if (new Vector2(x, z).sqrMagnitude < 30 || new Vector2(x - 12, z + 6).sqrMagnitude < 36) return 2.6f;
            return Mathf.Lerp(2.6f, 5f, Mathf.InverseLerp(0.9f, 2f, road));
        }

        /// <summary>The nearest dry spot to one in the water.</summary>
        public static Vector3 Ashore(Vector3 at)
        {
            var lake = new Vector2(at.x - VillageLayout.LakeCenter.x, at.z - VillageLayout.LakeCenter.z);
            bool inLake = lake.magnitude < VillageLayout.LakeRadius + 12;
            float side = Mathf.Sign(at.x - VillageLayout.RiverX(at.z)); if (side == 0) side = 1;
            var way = inLake ? (lake.sqrMagnitude > 0.01f ? lake.normalized : Vector2.up) : new Vector2(side, 0);
            for (float d = 0; d < 70; d += 0.5f)
            {
                float x = at.x + way.x * d, z = at.z + way.y * d;
                if (!inLake && VillageLayout.DistanceToRiver(new Vec2(x, z)) < VillageLayout.RiverHalfWidth + 0.4f) continue;
                if (!IsWater(x, z)) return new Vector3(x, TerrainBuilder.Height(x, z), z);
            }
            return TerrainBuilder.Ground(0, 4);
        }

        // ------------------------------------------------------------------ letting go

        /// <summary>What the speed of a finger makes of a throw, both in metres a second on the ground: quick at first, and never too much.</summary>
        public static float Throw(float finger, float top) => top * (1 - Mathf.Exp(-finger / (top * 1.25f)));

        public static void Release(Body b, Vector3 finger)
        {
            b.held = false; b.still = false; b.gone = 0; b.skips = 0; b.over = float.MinValue; b.perched = b.climbing = 0;
            finger.y = 0;
            float speed = Throw(finger.magnitude, b.Make.top);
            // it keeps what speed it has where the hand did no more than hold it
            var flat = new Vector3(b.v.x, 0, b.v.z);
            var v = finger.sqrMagnitude > 1f ? finger.normalized * speed : flat * 0.5f;
            b.v = v; b.flying = b.Make.carry > 0 || b.at.y > Floor(b.at.x, b.at.z) + b.Make.radius + 0.3f;
            if (b.flying) b.v.y = speed > 3 ? speed * b.Make.loft + 1.2f : 0;
            else if (speed > 12 && b.Kind == LooseKind.Pebble) { b.v.y = 1.6f; b.flying = true; }   // a flick makes it hop
            b.spin = Mathf.Clamp(speed * 40f, 60f, 900f);
        }

        // ------------------------------------------------------------------ moving

        /// <summary>Move a thing on by so many seconds. What it met on the way comes back.</summary>
        public Met Tick(Body b, float dt)
        {
            var met = Met.Nothing;
            if (_checked < 0 || (_checked += dt) > 2f) { _checked = 0; Look(); }
            dt = Mathf.Min(dt, 0.25f);
            while (dt > 1e-5f && !b.still)
            {
                float h = Mathf.Min(dt, Step); dt -= h;
                met |= One(b, h);
                if ((met & (Met.Water | Met.Ashore)) != 0) break;
                if (b.Make.breaks && !b.held && (met & (Met.Ground | Met.Wall | Met.Roof | Met.Tree)) != 0) break;
            }
            return met;
        }

        Met One(Body b, float h)
        {
            var m = b.Make; var met = Met.Nothing;
            if (b.under > 0)
            {
                b.under -= h;
                if (b.under > 0) return met;
                b.at = Ashore(b.at) + Vector3.up * m.radius; b.v = Vector3.zero; b.still = true;
                return Met.Ashore | Met.Still;
            }
            float floor = Under(b) + m.radius;
            bool aloft = false;      // the hand has lifted it off the ground
            if (b.held)
            {
                float high = Mathf.Max(floor + m.carry, b.over), roof = float.MinValue;
                if (b.climbing > 0) { b.climbing -= h; high = Mathf.Max(high, b.climb); }
                if (m.Light)
                {
                    // over a house it keeps clear of the roof; under a porch it may stay under it
                    float top = _roof(b.at);
                    if (top > float.MinValue && (b.at.y > top - 0.3f || Indoors(b.at))) { roof = top + m.radius; high = Mathf.Max(high, roof + 0.1f); }
                }
                // on its way to the finger like something on a rubber band: quick, and without swinging past it
                var way = new Vector3(b.goal.x - b.at.x, 0, b.goal.z - b.at.z);
                var pull = way * 90f - new Vector3(b.v.x, 0, b.v.z) * 18f;
                if (pull.sqrMagnitude > m.pull * m.pull * 4) pull = pull.normalized * (m.pull * 2);
                b.v += new Vector3(pull.x, 0, pull.z) * h;
                float s = b.Speed;
                if (s > m.top) { b.v.x *= m.top / s; b.v.z *= m.top / s; }
                b.v.y = 0;
                aloft = m.carry > 0 || high > floor + 0.05f || b.at.y > floor + 0.25f;
                float y = aloft ? Mathf.Lerp(b.at.y, high, 1 - Mathf.Exp(-h * 14)) : floor;
                if (y < roof) y = Mathf.Min(roof, Mathf.Max(y, b.at.y + 45 * h));      // however fast it goes, it isn't lost under a steep roof
                b.at.y = y;
            }
            else if (b.flying)
            {
                b.v.y = Mathf.Max(b.v.y - Gravity * h, -m.sink);
                if (m.air > 0) { float k = Mathf.Exp(-m.air * h); b.v.x *= k; b.v.z *= k; }
                b.at.y += b.v.y * h;
            }
            else
            {
                float s = b.Speed;
                float slow = (Rough(b.at.x, b.at.z) + 0.15f * s) * m.drag * h;
                // a slope pulls, but nothing sets off by itself
                var n = TerrainBuilder.Normal(b.at.x, b.at.z);
                if (s > 0.6f) { b.v.x += n.x * 8f * h; b.v.z += n.z * 8f * h; }
                s = b.Speed;
                if (s <= slow + 0.05f)
                {
                    b.v = Vector3.zero; b.at.y = floor;
                    if (!LiesFlat(b, h)) return met;
                    b.still = true;
                    return Met.Still;
                }
                b.v.x *= (s - slow) / s; b.v.z *= (s - slow) / s;
            }

            var from = b.at;
            b.at.x += b.v.x * h; b.at.z += b.v.z * h;
            const float Edge = VillageLayout.WorldHalfSize - 8;
            if (Mathf.Abs(b.at.x) > Edge) { b.at.x = Mathf.Sign(b.at.x) * Edge; b.v.x *= -0.4f; }
            if (Mathf.Abs(b.at.z) > Edge) { b.at.z = Mathf.Sign(b.at.z) * Edge; b.v.z *= -0.4f; }

            bool carried = b.held && m.carry > 0;
            if (!carried) met |= Walls(b);
            if (!carried && b.at.y < Floor(b.at.x, b.at.z) + 3f)
            {
                var (d, trunk) = Trunk(b.at);
                if (d < m.radius)
                {
                    var away = new Vector3(b.at.x - trunk.x, 0, b.at.z - trunk.z); away = away.sqrMagnitude > 1e-6f ? away.normalized : -new Vector3(b.v.x, 0, b.v.z).normalized;
                    b.at += away * (m.radius - d); Bump(b, away, m.wall); met |= Met.Tree;
                }
            }

            floor = Under(b) + m.radius;
            if (b.held) { if (!aloft) b.at.y = floor; }
            else if (IsWater(b.at.x, b.at.z))
            {
                float water = TerrainBuilder.RiverSurface(b.at.z);
                if (b.at.y <= water + m.radius * 0.5f)
                {
                    float s = b.Speed;
                    if (m.skips && s > 7.5f && b.skips < 12) { b.v.x *= 0.82f; b.v.z *= 0.82f; b.v.y = 1.5f + s * 0.11f; b.at.y = water + m.radius * 0.5f; b.flying = true; b.skips++; b.blow = s; met |= Met.Skip; }
                    else { b.under = 1.4f; b.blow = Mathf.Max(s, -b.v.y); b.v = Vector3.zero; b.at.y = water - 1f; met |= Met.Water; }
                }
                else if (!b.flying) { b.flying = true; b.v.y = 0; }   // over the bank
            }
            else
            {
                // On a roof: down it slides, the way the roof slopes, and a flat one is left the shortest way. (From below nothing
                // comes up through an awning.)
                float roof = b.flying ? _roof(b.at) : float.MinValue;
                bool inside = roof > float.MinValue && Indoors(b.at);
                if (roof > float.MinValue) roof += m.radius;
                if (roof > float.MinValue && b.at.y <= roof && b.at.y > roof - (inside ? 1.6f : 0.45f))
                {
                    var n = Slope(b.at);
                    float into = -Vector3.Dot(b.v, n);
                    if (into > 0) { if (b.perched <= 0) b.blow = into; b.v += n * (into * (into > 3 ? 1 + m.bounce * 0.5f : 1)); }
                    b.at.y = roof; met |= Met.Roof;
                    b.perched += h;
                    var off = Off(b.at) * ((5 + b.perched * 9) * h);
                    b.v.x = b.v.x * (1 - 1.6f * h) + off.x; b.v.z = b.v.z * (1 - 1.6f * h) + off.z;
                    if (b.perched > 5) { var clear = Beside(b.at, m.radius + 0.3f); b.at.x = clear.x; b.at.z = clear.z; b.perched = 0; }   // stuck behind a chimney
                }
                else if (b.flying && b.at.y <= floor)
                {
                    b.blow = -b.v.y; b.at.y = floor; met |= Met.Ground;
                    if (-b.v.y * m.bounce > 1.1f) { b.v.y = -b.v.y * m.bounce; b.v.x *= 0.82f; b.v.z *= 0.82f; } else { b.v.y = 0; b.flying = false; }
                }
                else if (!b.flying)
                {
                    // over the edge of a step it falls, up one it is lifted
                    if (b.at.y > floor + 0.35f) { b.flying = true; b.v.y = 0; } else b.at.y = Mathf.Lerp(b.at.y, floor, 1 - Mathf.Exp(-h * 30));
                }
            }

            Turn(b, b.at - from, h);
            if (!b.held) b.gone += new Vector2(b.at.x - from.x, b.at.z - from.z).magnitude;
            return met;
        }

        /// <summary>What it goes over: the ground, or the water as long as a hand keeps it from sinking.</summary>
        static float Under(Body b)
        {
            float f = Floor(b.at.x, b.at.z);
            return b.held && IsWater(b.at.x, b.at.z) ? Mathf.Max(f, TerrainBuilder.RiverSurface(b.at.z) - 0.1f) : f;
        }

        /// <summary>Within the walls of a house.</summary>
        bool Indoors(Vector3 at)
        {
            foreach (var x in _boxes)
            {
                float dx = at.x - x.x, dz = at.z - x.z;
                if (dx * dx + dz * dz < x.far * x.far && Mathf.Abs(dx * x.cs + dz * x.sn) < x.hx && Mathf.Abs(-dx * x.sn + dz * x.cs) < x.hz) return true;
            }
            return false;
        }

        /// <summary>Which way the roof faces here.</summary>
        Vector3 Slope(Vector3 at)
        {
            const float E = 0.4f;
            float mid = _roof(at);
            float To(float x, float z) { float y = _roof(new Vector3(at.x + x, at.y, at.z + z)); return y == float.MinValue ? mid : Mathf.Clamp(y, mid - 1.2f, mid + 1.2f); }
            return new Vector3(To(-E, 0) - To(E, 0), 2 * E, To(0, -E) - To(0, E)).normalized;
        }

        /// <summary>The shortest way off the roof of the house that is nearest to this.</summary>
        Vector3 Off(Vector3 at)
        {
            float best = 9; var off = Vector3.zero;
            foreach (var x in _boxes)
            {
                float dx = at.x - x.x, dz = at.z - x.z;
                if (dx * dx + dz * dz > (x.far + 4) * (x.far + 4)) continue;
                float lx = dx * x.cs + dz * x.sn, lz = -dx * x.sn + dz * x.cs, ex = Mathf.Abs(lx) - x.hx, ez = Mathf.Abs(lz) - x.hz, near = Mathf.Max(ex, ez);
                if (near >= best) continue;
                best = near;
                float ox = ex > ez ? (lx < 0 ? -1 : 1) : 0, oz = ex > ez ? 0 : (lz < 0 ? -1 : 1);
                off = new Vector3(ox * x.cs - oz * x.sn, 0, ox * x.sn + oz * x.cs);
            }
            return off;
        }

        /// <summary>What is flat falls over before it lies still.</summary>
        static bool LiesFlat(Body b, float h)
        {
            if (b.Kind != LooseKind.Cloth && b.Kind != LooseKind.Sign) return true;
            Vector3 face = b.turn * Vector3.forward, to = face.y >= 0 ? Vector3.up : Vector3.down;
            b.turn = Quaternion.RotateTowards(Quaternion.identity, Quaternion.FromToRotation(face, to), h * 330) * b.turn;
            return Vector3.Angle(face, to) < 2;
        }

        /// <summary>Push somebody on foot out of the walls, so that they run along them instead.</summary>
        public Vector3 Beside(Vector3 at, float radius)
        {
            foreach (var x in _boxes)
            {
                float dx = at.x - x.x, dz = at.z - x.z, far = x.far + radius;
                if (dx * dx + dz * dz > far * far) continue;
                float lx = dx * x.cs + dz * x.sn, lz = -dx * x.sn + dz * x.cs;
                float ex = x.hx + radius - Mathf.Abs(lx), ez = x.hz + radius - Mathf.Abs(lz);
                if (ex <= 0 || ez <= 0) continue;
                if (ex < ez) lx += lx < 0 ? -ex : ex; else lz += lz < 0 ? -ez : ez;
                at.x = x.x + lx * x.cs - lz * x.sn; at.z = x.z + lx * x.sn + lz * x.cs;
            }
            return at;
        }

        Met Walls(Body b)
        {
            var m = b.Make; var met = Met.Nothing;
            for (int i = 0; i < _boxes.Count; i++)
            {
                var x = _boxes[i];
                float dx = b.at.x - x.x, dz = b.at.z - x.z, far = x.far + m.radius;
                if (dx * dx + dz * dz > far * far) continue;
                float lx = dx * x.cs + dz * x.sn, lz = -dx * x.sn + dz * x.cs;
                float cx = Mathf.Clamp(lx, -x.hx, x.hx), cz = Mathf.Clamp(lz, -x.hz, x.hz);
                float ox = lx - cx, oz = lz - cz, d2 = ox * ox + oz * oz;
                if (d2 >= m.radius * m.radius) continue;
                bool inside = d2 <= 1e-8f;
                float nx, nz, push;
                if (!inside) { float d = Mathf.Sqrt(d2); nx = ox / d; nz = oz / d; push = m.radius - d; }
                else
                {
                    // out by the nearest wall
                    float ex = x.hx - Mathf.Abs(lx), ez = x.hz - Mathf.Abs(lz);
                    if (ex < ez) { nx = lx < 0 ? -1 : 1; nz = 0; push = ex + m.radius; } else { nx = 0; nz = lz < 0 ? -1 : 1; push = ez + m.radius; }
                }
                var n = new Vector3(nx * x.cs - nz * x.sn, 0, nx * x.sn + nz * x.cs);
                if (b.flying || b.held)
                {
                    // what is high enough goes over it, or comes down on the roof (where a house has no eaves, that begins behind the wall)
                    float top = _roof(b.at);
                    for (float deep = m.radius + 0.3f; top == float.MinValue && deep < 2.5f; deep += 0.7f) top = _roof(b.at - n * deep);
                    bool known = top > float.MinValue;
                    // (the gap between two market stalls, or a building site: nothing to be seen there, and still in the way)
                    if (!known && b.held && m.Light) { top = Floor(b.at.x, b.at.z) + 2.6f; known = true; }
                    if (known ? b.at.y - m.radius > top - 0.6f : b.flying && b.at.y - m.radius > Floor(b.at.x, b.at.z) + 2.2f) continue;
                    if (b.held && m.Light && known)
                    {
                        if (inside) continue;       // on its way up already
                        // The finger is past this house. A hand doesn't stop at a wall: up it goes, and after the finger.
                        if ((b.goal.x - b.at.x) * n.x + (b.goal.z - b.at.z) * n.z < -1.2f) { b.climb = top + m.radius + 0.1f; b.climbing = 0.4f; }
                    }
                }
                b.at += n * push;
                float into = -(b.v.x * n.x + b.v.z * n.z);
                if (into <= 0) continue;
                Bump(b, n, m.wall);
                b.wall = x.id; met |= Met.Wall;
            }
            return met;
        }

        /// <summary>
        /// Two loose things run into each other, like marbles. What is heavy hardly notices, and what is held doesn't give way.
        /// </summary>
        /// <returns>How hard, in metres a second. Nothing: they don't touch, or are parting already.</returns>
        public static float Clash(Body a, Body b)
        {
            var d = b.at - a.at;
            float room = a.Make.radius + b.Make.radius;
            if (d.sqrMagnitude >= room * room) return 0;
            if (!a.flying && !b.flying) d.y = 0;       // on the ground they only meet sideways
            float far = d.magnitude, givesA = a.held ? 0 : 1 / a.Make.heavy, givesB = b.held ? 0 : 1 / b.Make.heavy;
            if (givesA + givesB <= 0) return 0;
            var n = far > 1e-4f ? d / far : Vector3.right;
            float apart = Mathf.Max(0, room - far) / (givesA + givesB), into = Vector3.Dot(a.v - b.v, n);
            a.at -= n * (apart * givesA); b.at += n * (apart * givesB);
            if (into <= 0) return 0;
            float blow = into * 1.6f / (givesA + givesB);
            Struck(a, n * (-blow * givesA)); Struck(b, n * (blow * givesB));
            return into;
        }

        static void Struck(Body b, Vector3 by)
        {
            if (b.held) return;
            b.v += by;
            if (b.still) { b.still = false; b.gone = 0; b.skips = 0; }
            if (b.v.y > 0.8f) b.flying = true; else if (!b.flying) b.v.y = 0;
        }

        static void Bump(Body b, Vector3 n, float keeps)
        {
            float into = -(b.v.x * n.x + b.v.z * n.z);
            if (into <= 0) return;
            b.blow = into; b.face = n;
            float k = b.held ? 1 : 1 + keeps;    // what is held only slides along
            b.v.x += n.x * into * k; b.v.z += n.z * into * k;
        }

        static void Turn(Body b, Vector3 moved, float h)
        {
            float d = new Vector2(moved.x, moved.z).magnitude;
            if (d > 1e-4f) b.yaw = Mathf.Atan2(moved.x, moved.z) * Mathf.Rad2Deg;
            switch (b.Kind)
            {
                case LooseKind.Pebble: case LooseKind.Melon: case LooseKind.Hive: case LooseKind.Trinket: case LooseKind.Lantern:
                    if (b.held && b.Make.carry > 0) { b.turn = Quaternion.Slerp(b.turn, Lean(b), 1 - Mathf.Exp(-h * 8)); break; }
                    if (d > 1e-5f) b.turn = Quaternion.AngleAxis(d / b.Make.radius * Mathf.Rad2Deg, new Vector3(moved.z, 0, -moved.x).normalized) * b.turn;
                    break;
                case LooseKind.Barrel:
                    // on its side, always across the way it goes; spin counts how far round it has rolled
                    b.spin = Mathf.Repeat(b.spin + d / b.Make.radius * Mathf.Rad2Deg, 360);
                    b.turn = Quaternion.Slerp(b.turn, Quaternion.Euler(0, b.yaw, 0), d > 1e-4f ? 1 - Mathf.Exp(-h * (4 + b.Speed * 2)) : 0);
                    break;
                case LooseKind.Sign:
                    if (b.held) b.turn = Quaternion.Slerp(b.turn, Lean(b), 1 - Mathf.Exp(-h * 8));
                    else if (b.flying) b.turn = Quaternion.AngleAxis(b.spin * h, Vector3.up) * Quaternion.Slerp(b.turn, Quaternion.Euler(-90, b.turn.eulerAngles.y, 0), 1 - Mathf.Exp(-h * 5));
                    else b.turn = Quaternion.AngleAxis(b.Speed * 40f * h, Vector3.up) * b.turn;
                    break;
                case LooseKind.Cloth:
                    b.spin += h * (b.held ? 1 : 1 + b.Speed * 0.1f);
                    b.turn = Quaternion.Slerp(b.turn, b.held || b.flying ? Lean(b) * Quaternion.Euler(Mathf.Sin(b.spin * 9f) * 14f, 0, Mathf.Cos(b.spin * 7f) * 12f) : Quaternion.Euler(-88, b.yaw, 0), 1 - Mathf.Exp(-h * 9));
                    break;
                case LooseKind.Cart:
                    if (b.Speed > 0.4f)
                    {
                        // it turns its shafts the way it is pulled, and backs up rather than turn right round
                        float want = b.yaw, now = b.turn.eulerAngles.y;
                        if (Mathf.Abs(Mathf.DeltaAngle(now, want)) > 100) want += 180;
                        b.turn = Quaternion.Euler(0, Mathf.MoveTowardsAngle(now, want, (60 + b.Speed * 22) * h), 0);
                    }
                    b.spin = Mathf.Repeat(b.spin + d / 0.55f * Mathf.Rad2Deg, 360);
                    break;
            }
        }

        /// <summary>What hangs from a hand trails behind it.</summary>
        static Quaternion Lean(Body b)
        {
            float tilt = Mathf.Min(48, b.Speed * 3.4f);
            var across = new Vector3(b.v.z, 0, -b.v.x);
            var upright = Quaternion.Euler(0, b.Kind == LooseKind.Cloth || b.Kind == LooseKind.Sign ? b.yaw + 90 : 0, 0);
            return across.sqrMagnitude > 0.01f ? Quaternion.AngleAxis(-tilt, -across.normalized) * upright : upright;
        }
    }
}
