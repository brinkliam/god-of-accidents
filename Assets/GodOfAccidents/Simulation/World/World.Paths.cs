using System;
using System.Collections.Generic;

namespace GOA.Sim
{
    /// <summary>
    /// Walking around buildings. Every travel path is bent around any building it would cut through:
    /// it goes to the nearest corner, follows the walls (a metre out) the short way round, and carries on.
    /// Paths still end at the door, so a villager arriving from behind a house walks round to the front.
    /// </summary>
    public partial class World
    {
        const float WallTest = 0.3f;    // a path this close to a wall counts as going through
        const float WallClear = 1.0f;   // detours keep this far from the walls

        public List<Vec2> AvoidBuildings(List<Vec2> path)
        {
            if (path == null || path.Count < 2) return path;
            var outp = new List<Vec2>(path.Count + 8) { path[0] };
            int budget = 24;   // detours per walk; tightly packed buildings can't make a walk explode
            for (int i = 1; i < path.Count; i++) AppendAround(outp, outp[outp.Count - 1], path[i], 0, ref budget);
            return outp;
        }

        void AppendAround(List<Vec2> outp, Vec2 a, Vec2 b, int depth, ref int budget)
        {
            if (depth > 3 || budget <= 0 || Vec2.Distance(a, b) < 0.05f) { if (Vec2.Distance(outp[outp.Count - 1], b) > 0.05f) outp.Add(b); return; }
            Building hit = null; float bestT = float.MaxValue;
            var near = NearSegment(a, b);
            for (int n = 0; n < near.Count; n++)
            {
                ref var bi = ref _bInfo[near[n]];
                var bd = bi.b;
                if (bd.destroyed && bd.buildProgress <= 0) continue;
                if (!bd.Complete && bd.buildProgress < 0.15f) continue;
                if (SegDistSq(a, b, bd.pos) > bi.r2) continue;   // nowhere near: skip the box test
                // local coordinates (rotation by -angle, cached)
                float ax = a.x - bd.pos.x, az = a.z - bd.pos.z, bx = b.x - bd.pos.x, bz = b.z - bd.pos.z;
                var la = new Vec2(ax * bi.cs + az * bi.sn, -ax * bi.sn + az * bi.cs);
                var lb = new Vec2(bx * bi.cs + bz * bi.sn, -bx * bi.sn + bz * bi.cs);
                // a walk that starts or ends against this building (its door, a builder's spot) is not a crossing
                if (Inside(la, bi.hx, bi.hz) || Inside(lb, bi.hx, bi.hz)) continue;
                if (SegmentHitsBox(la, lb, bi.hx, bi.hz, out float t) && t < bestT) { bestT = t; hit = bd; }
            }
            if (hit == null) { outp.Add(b); return; }
            budget--;

            // the four corners, a metre clear of the walls, in order round the building
            float cx = hit.size.x * 0.5f + WallClear, cz = hit.size.z * 0.5f + WallClear;
            var c = new[] { ToWorld(hit, new Vec2(cx, cz)), ToWorld(hit, new Vec2(-cx, cz)), ToWorld(hit, new Vec2(-cx, -cz)), ToWorld(hit, new Vec2(cx, -cz)) };
            int ia = Nearest(c, a), ib = Nearest(c, b);
            var fwd = new List<Vec2>(); var back = new List<Vec2>();
            for (int k = ia; ; k = (k + 1) % 4) { fwd.Add(c[k]); if (k == ib) break; }
            for (int k = ia; ; k = (k + 3) % 4) { back.Add(c[k]); if (k == ib) break; }
            var way = Around(a, fwd, b) <= Around(a, back, b) ? fwd : back;

            var prev = a;
            foreach (var p in way) { AppendAround(outp, prev, p, depth + 1, ref budget); prev = outp[outp.Count - 1]; }
            AppendAround(outp, prev, b, depth + 1, ref budget);
        }

        // a coarse grid of buildings so a walk only looks at the few beside it, with each building's rotation
        // and size cached (they never change once placed); rebuilt when buildings are added
        struct BInfo { public Building b; public float cs, sn, hx, hz, r2; }
        const float GridCell = 12f;
        readonly Dictionary<long, List<int>> _bGrid = new Dictionary<long, List<int>>();
        readonly List<int> _near = new List<int>();
        BInfo[] _bInfo = new BInfo[0];
        int _bGridCount = -1; float _bGridReach;

        static long CellKey(int x, int z) => ((long)x << 32) ^ (uint)z;

        List<int> NearSegment(Vec2 a, Vec2 b)
        {
            if (_bGridCount != Buildings.Count)
            {
                _bGrid.Clear(); _bGridReach = 0; _bGridCount = Buildings.Count;
                _bInfo = new BInfo[Buildings.Count];
                for (int i = 0; i < Buildings.Count; i++)
                {
                    var bd = Buildings[i];
                    float hx = bd.size.x * 0.5f + WallTest, hz = bd.size.z * 0.5f + WallTest;
                    _bInfo[i] = new BInfo { b = bd, cs = (float)Math.Cos(bd.rotation), sn = (float)Math.Sin(bd.rotation), hx = hx, hz = hz, r2 = hx * hx + hz * hz };
                    float r = (float)Math.Sqrt(hx * hx + hz * hz);
                    if (r > _bGridReach) _bGridReach = r;
                    long k = CellKey((int)Math.Floor(bd.pos.x / GridCell), (int)Math.Floor(bd.pos.z / GridCell));
                    if (!_bGrid.TryGetValue(k, out var list)) _bGrid[k] = list = new List<int>();
                    list.Add(i);
                }
            }
            _near.Clear();
            int x0 = (int)Math.Floor((Math.Min(a.x, b.x) - _bGridReach) / GridCell), x1 = (int)Math.Floor((Math.Max(a.x, b.x) + _bGridReach) / GridCell);
            int z0 = (int)Math.Floor((Math.Min(a.z, b.z) - _bGridReach) / GridCell), z1 = (int)Math.Floor((Math.Max(a.z, b.z) + _bGridReach) / GridCell);
            if ((long)(x1 - x0 + 1) * (z1 - z0 + 1) > 400) { for (int i = 0; i < _bInfo.Length; i++) _near.Add(i); return _near; }
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                    if (_bGrid.TryGetValue(CellKey(x, z), out var list)) _near.AddRange(list);
            return _near;
        }

        static float SegDistSq(Vec2 a, Vec2 b, Vec2 p)
        {
            float dx = b.x - a.x, dz = b.z - a.z, L = dx * dx + dz * dz;
            float t = L > 1e-6f ? ((p.x - a.x) * dx + (p.z - a.z) * dz) / L : 0;
            t = t < 0 ? 0 : t > 1 ? 1 : t;
            float ex = a.x + dx * t - p.x, ez = a.z + dz * t - p.z;
            return ex * ex + ez * ez;
        }

        static float Around(Vec2 a, List<Vec2> way, Vec2 b)
        {
            float L = Vec2.Distance(a, way[0]);
            for (int i = 1; i < way.Count; i++) L += Vec2.Distance(way[i - 1], way[i]);
            return L + Vec2.Distance(way[way.Count - 1], b);
        }

        static int Nearest(Vec2[] c, Vec2 p)
        {
            int best = 0; float d = float.MaxValue;
            for (int i = 0; i < c.Length; i++) { float di = Vec2.Distance(c[i], p); if (di < d) { d = di; best = i; } }
            return best;
        }

        static Vec2 ToLocal(Building b, Vec2 p)
        {
            var l = p - b.pos;
            float cs = (float)Math.Cos(-b.rotation), sn = (float)Math.Sin(-b.rotation);
            return new Vec2(l.x * cs - l.z * sn, l.x * sn + l.z * cs);
        }

        static Vec2 ToWorld(Building b, Vec2 l)
        {
            float cs = (float)Math.Cos(b.rotation), sn = (float)Math.Sin(b.rotation);
            return b.pos + new Vec2(l.x * cs - l.z * sn, l.x * sn + l.z * cs);
        }

        static bool Inside(Vec2 l, float hx, float hz) => Math.Abs(l.x) < hx && Math.Abs(l.z) < hz;

        /// <summary>Does segment a-b pass through the box |x| &lt; hx, |z| &lt; hz? t is where it enters (0..1).</summary>
        static bool SegmentHitsBox(Vec2 a, Vec2 b, float hx, float hz, out float t)
        {
            float t0 = 0, t1 = 1;
            float dx = b.x - a.x, dz = b.z - a.z;
            t = 0;
            if (!Clip(-dx, a.x + hx, ref t0, ref t1) || !Clip(dx, hx - a.x, ref t0, ref t1)) return false;
            if (!Clip(-dz, a.z + hz, ref t0, ref t1) || !Clip(dz, hz - a.z, ref t0, ref t1)) return false;
            t = t0;
            return t1 - t0 > 1e-4f;
        }

        static bool Clip(float p, float q, ref float t0, ref float t1)
        {
            if (Math.Abs(p) < 1e-7f) return q >= 0;
            float r = q / p;
            if (p < 0) { if (r > t1) return false; if (r > t0) t0 = r; }
            else { if (r < t0) return false; if (r < t1) t1 = r; }
            return true;
        }

        /// <summary>For tests: does any walking segment of this path cut through a standing building?</summary>
        public bool PathCrossesBuilding(List<Vec2> path)
        {
            for (int i = 1; i < path.Count; i++)
                foreach (var bd in Buildings)
                {
                    if (!bd.Complete) continue;
                    float hx = bd.size.x * 0.5f, hz = bd.size.z * 0.5f;
                    var la = ToLocal(bd, path[i - 1]); var lb = ToLocal(bd, path[i]);
                    if (Inside(la, hx + WallTest, hz + WallTest) || Inside(lb, hx + WallTest, hz + WallTest)) continue;
                    if (SegmentHitsBox(la, lb, hx, hz, out _)) return true;
                }
            return false;
        }
    }
}
