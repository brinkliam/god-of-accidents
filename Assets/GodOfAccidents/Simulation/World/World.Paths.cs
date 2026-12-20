using System;
using System.Collections.Generic;

namespace GOA.Sim
{
    /// <summary>
    /// Walking around buildings. A walk into or out of a building goes through the wall nearest its target (its door,
    /// for a door point), and any leg that would cut through a building is replaced by the shortest way round:
    /// a small search over building corners (a metre clear of the walls, pushed further out where neighbours crowd in)
    /// in which every leg is clear. Routes between the same two points repeat all day, so results are cached for as long
    /// as the set of standing buildings is unchanged. The cache is a pure function of that state, so replays match.
    /// </summary>
    public partial class World
    {
        const float WallTest = 0.3f;    // a path this close to a wall counts as going through
        const float WallClear = 1.0f;   // detours keep this far from the walls

        public List<Vec2> AvoidBuildings(List<Vec2> path)
        {
            if (path == null || path.Count < 2) return path;
            RefreshStanding();
            path = ThroughDoors(path);
            var outp = new List<Vec2>(path.Count + 8) { path[0] };
            for (int i = 1; i < path.Count; i++)
            {
                var a = outp[outp.Count - 1]; var b = path[i];
                if (Vec2.Distance(a, b) < 0.05f) continue;
                if (!Blocked(a, b)) { outp.Add(b); continue; }
                foreach (var p in Detour(a, b)) outp.Add(p);
            }
            return outp;
        }

        // ------------------------------------------------------------------ doors

        /// <summary>A walk into a building (its door, a spot against its wall) first goes to just outside the nearest wall,
        /// so only that last short step crosses the wall line. Same leaving. A lane junction that happens to sit inside a
        /// wall is walked past, not into.</summary>
        List<Vec2> ThroughDoors(List<Vec2> path)
        {
            var outp = new List<Vec2>(path.Count + 4) { path[0] };
            int prevIn = Containing(path[0]);
            for (int i = 1; i < path.Count; i++)
            {
                var p = path[i];
                int inP = Containing(p);
                if (inP == prevIn) { outp.Add(p); continue; }
                if (prevIn >= 0) outp.Add(Outside(prevIn, path[i - 1]));
                if (inP >= 0)
                {
                    outp.Add(Outside(inP, p));
                    if (i < path.Count - 1 && Containing(path[i + 1]) != inP) { prevIn = -1; continue; }
                }
                outp.Add(p);
                prevIn = inP;
            }
            return outp;
        }

        /// <summary>Index (into the cached building info) of a standing building whose footprint holds p, or -1.</summary>
        int Containing(Vec2 p)
        {
            var near = NearSegment(p, p);
            for (int n = 0; n < near.Count; n++)
            {
                int i = near[n];
                if (!_standing[i]) continue;
                if (Inside(LocalOf(ref _bInfo[i], p), _bInfo[i].hx, _bInfo[i].hz)) return i;
            }
            return -1;
        }

        static Vec2 LocalOf(ref BInfo bi, Vec2 p)
        {
            float x = p.x - bi.b.pos.x, z = p.z - bi.b.pos.z;
            return new Vec2(x * bi.cs + z * bi.sn, -x * bi.sn + z * bi.cs);
        }

        static Vec2 WorldOf(ref BInfo bi, Vec2 l) => bi.b.pos + new Vec2(l.x * bi.cs - l.z * bi.sn, l.x * bi.sn + l.z * bi.cs);

        /// <summary>Just outside the wall nearest to p (which is inside the footprint), clear of the corners.</summary>
        Vec2 Outside(int idx, Vec2 p)
        {
            ref var bi = ref _bInfo[idx];
            var l = LocalOf(ref bi, p);
            float ox = bi.hx + WallClear - WallTest, oz = bi.hz + WallClear - WallTest;
            float fx = Math.Max(0, bi.hx - WallTest - 0.3f), fz = Math.Max(0, bi.hz - WallTest - 0.3f);
            float dxp = bi.hx - l.x, dxn = bi.hx + l.x, dzp = bi.hz - l.z, dzn = bi.hz + l.z;
            float m = Math.Min(Math.Min(dxp, dxn), Math.Min(dzp, dzn));
            Vec2 o;
            if (m == dxp) o = new Vec2(ox, Clamp(l.z, fz));
            else if (m == dxn) o = new Vec2(-ox, Clamp(l.z, fz));
            else if (m == dzp) o = new Vec2(Clamp(l.x, fx), oz);
            else o = new Vec2(Clamp(l.x, fx), -oz);
            return WorldOf(ref bi, o);
        }

        static float Clamp(float v, float r) => v < -r ? -r : v > r ? r : v;

        // ------------------------------------------------------------------ detours

        /// <summary>Does a-b pass through a standing building (other than one it starts or ends in)?</summary>
        bool Blocked(Vec2 a, Vec2 b)
        {
            var near = NearSegment(a, b);
            for (int n = 0; n < near.Count; n++)
            {
                int i = near[n];
                if (!_standing[i]) continue;
                ref var bi = ref _bInfo[i];
                if (SegDistSq(a, b, bi.b.pos) > bi.r2) continue;
                var la = LocalOf(ref bi, a); var lb = LocalOf(ref bi, b);
                if (Inside(la, bi.hx, bi.hz) || Inside(lb, bi.hx, bi.hz)) continue;
                if (SegmentHitsBox(la, lb, bi.hx, bi.hz, out _)) return true;
            }
            return false;
        }

        readonly Dictionary<(int, int, int, int), Vec2[]> _detours = new Dictionary<(int, int, int, int), Vec2[]>();
        readonly List<Vec2> _nodes = new List<Vec2>();
        readonly List<int> _area = new List<int>();

        /// <summary>The shortest way from a to b round the buildings in between (b included, a not).</summary>
        Vec2[] Detour(Vec2 a, Vec2 b)
        {
            var key = (BitConverter.SingleToInt32Bits(a.x), BitConverter.SingleToInt32Bits(a.z), BitConverter.SingleToInt32Bits(b.x), BitConverter.SingleToInt32Bits(b.z));
            if (_detours.TryGetValue(key, out var hit)) return hit;
            if (_detours.Count > 20000) _detours.Clear();

            // most walks have one building in the way: go round its nearer side if that is clear
            var simple = AroundFirst(a, b);
            if (simple != null) { _detours[key] = simple; return simple; }

            // corners of every standing building around the walk, each pushed clear of any neighbour it lands in
            _nodes.Clear(); _nodes.Add(a); _nodes.Add(b);
            float pad = 8f;
            var lo = new Vec2(Math.Min(a.x, b.x) - pad, Math.Min(a.z, b.z) - pad);
            var hi = new Vec2(Math.Max(a.x, b.x) + pad, Math.Max(a.z, b.z) + pad);
            _area.Clear(); _area.AddRange(NearSegment(lo, hi));
            foreach (int i in _area)
            {
                if (!_standing[i]) continue;
                float cx = _bInfo[i].hx - WallTest + WallClear, cz = _bInfo[i].hz - WallTest + WallClear;
                for (int k = 0; k < 4; k++)
                {
                    float sx = k == 0 || k == 3 ? 1 : -1, sz = k < 2 ? 1 : -1;
                    for (float extra = 0; extra <= 4f; extra += 1f)
                    {
                        var c = WorldOf(ref _bInfo[i], new Vec2(sx * (cx + extra), sz * (cz + extra)));
                        if (Containing(c) < 0) { _nodes.Add(c); break; }
                    }
                }
            }

            // Dijkstra over the corners; a leg counts only if it is clear of every building
            int N = _nodes.Count;
            var dist = new float[N]; var prev = new int[N]; var done = new bool[N];
            for (int i = 0; i < N; i++) { dist[i] = float.MaxValue; prev[i] = -1; }
            dist[0] = 0;
            for (int it = 0; it < N; it++)
            {
                int u = -1; float best = float.MaxValue;
                for (int i = 0; i < N; i++) if (!done[i] && dist[i] < best) { best = dist[i]; u = i; }
                if (u < 0 || u == 1) break;
                done[u] = true;
                for (int v = 0; v < N; v++)
                {
                    if (done[v]) continue;
                    float d = dist[u] + Vec2.Distance(_nodes[u], _nodes[v]);
                    if (d >= dist[v]) continue;
                    if (Blocked(_nodes[u], _nodes[v])) continue;
                    dist[v] = d; prev[v] = u;
                }
            }
            Vec2[] route;
            if (prev[1] < 0) route = new[] { b };   // boxed in: walk straight rather than stand still
            else
            {
                var rev = new List<Vec2>();
                for (int v = 1; v != 0; v = prev[v]) rev.Add(_nodes[v]);
                rev.Reverse();
                route = rev.ToArray();
            }
            _detours[key] = route;
            return route;
        }

        Vec2[] AroundFirst(Vec2 a, Vec2 b)
        {
            int first = -1; float bestT = float.MaxValue;
            var near = NearSegment(a, b);
            for (int n = 0; n < near.Count; n++)
            {
                int i = near[n];
                if (!_standing[i]) continue;
                ref var bi = ref _bInfo[i];
                if (SegDistSq(a, b, bi.b.pos) > bi.r2) continue;
                var la = LocalOf(ref bi, a); var lb = LocalOf(ref bi, b);
                if (Inside(la, bi.hx, bi.hz) || Inside(lb, bi.hx, bi.hz)) continue;
                if (SegmentHitsBox(la, lb, bi.hx, bi.hz, out float t) && t < bestT) { bestT = t; first = i; }
            }
            if (first < 0) return null;
            float cx = _bInfo[first].hx - WallTest + WallClear, cz = _bInfo[first].hz - WallTest + WallClear;
            var c = new Vec2[4];
            for (int k = 0; k < 4; k++)
            {
                float sx = k == 0 || k == 3 ? 1 : -1, sz = k < 2 ? 1 : -1;
                c[k] = WorldOf(ref _bInfo[first], new Vec2(sx * cx, sz * cz));
                if (Containing(c[k]) >= 0) return null;   // crowded: leave it to the full search
            }
            int ia = NearestOf(c, a), ib = NearestOf(c, b);
            Vec2[] best = null; float bestLen = float.MaxValue;
            for (int dir = 1; dir <= 3; dir += 2)
            {
                var way = new List<Vec2>();
                for (int k = ia; ; k = (k + dir) % 4) { way.Add(c[k]); if (k == ib) break; }
                way.Add(b);
                float len = 0; var prev = a; bool ok = true;
                foreach (var p in way) { len += Vec2.Distance(prev, p); if (Blocked(prev, p)) { ok = false; break; } prev = p; }
                if (ok && len < bestLen) { bestLen = len; best = way.ToArray(); }
            }
            return best;
        }

        static int NearestOf(Vec2[] c, Vec2 p)
        {
            int best = 0;
            for (int i = 1; i < c.Length; i++) if (Vec2.Distance(c[i], p) < Vec2.Distance(c[best], p)) best = i;
            return best;
        }

        // ------------------------------------------------------------------ building cache

        // a coarse grid of buildings so a walk only looks at the few beside it, with each building's rotation
        // and size cached (they never change once placed); rebuilt when buildings are added
        struct BInfo { public Building b; public float cs, sn, hx, hz, r2; }
        const float GridCell = 12f;
        readonly Dictionary<long, List<int>> _bGrid = new Dictionary<long, List<int>>();
        readonly List<int> _near = new List<int>();
        BInfo[] _bInfo = new BInfo[0];
        bool[] _standing = new bool[0];
        long _standingHash = -1;
        int _bGridCount = -1; float _bGridReach;

        static long CellKey(int x, int z) => ((long)x << 32) ^ (uint)z;

        static bool Stands(Building b) => !(b.destroyed && b.buildProgress <= 0) && (b.Complete || b.buildProgress >= 0.15f);

        /// <summary>Which buildings block walking right now; any change (a fire, a finished cottage) clears the detour cache.</summary>
        void RefreshStanding()
        {
            EnsureGrid();
            long h = Buildings.Count;
            for (int i = 0; i < Buildings.Count; i++)
            {
                bool s = Stands(Buildings[i]);
                _standing[i] = s;
                if (s) h = h * 31 + i + 1;
            }
            if (h != _standingHash) { _standingHash = h; _detours.Clear(); }
        }

        void EnsureGrid()
        {
            if (_bGridCount == Buildings.Count) return;
            _bGrid.Clear(); _bGridReach = 0; _bGridCount = Buildings.Count;
            _bInfo = new BInfo[Buildings.Count];
            _standing = new bool[Buildings.Count];
            _standingHash = -1;
            for (int i = 0; i < Buildings.Count; i++)
            {
                var bd = Buildings[i];
                float hx = bd.size.x * 0.5f + WallTest, hz = bd.size.z * 0.5f + WallTest;
                _bInfo[i] = new BInfo { b = bd, cs = (float)Math.Cos(bd.rotation), sn = (float)Math.Sin(bd.rotation), hx = hx, hz = hz, r2 = hx * hx + hz * hz };
                _standing[i] = Stands(bd);
                float r = (float)Math.Sqrt(hx * hx + hz * hz);
                if (r > _bGridReach) _bGridReach = r;
                long k = CellKey((int)Math.Floor(bd.pos.x / GridCell), (int)Math.Floor(bd.pos.z / GridCell));
                if (!_bGrid.TryGetValue(k, out var list)) _bGrid[k] = list = new List<int>();
                list.Add(i);
            }
        }

        List<int> NearSegment(Vec2 a, Vec2 b)
        {
            EnsureGrid();
            _near.Clear();
            int x0 = (int)Math.Floor((Math.Min(a.x, b.x) - _bGridReach) / GridCell), x1 = (int)Math.Floor((Math.Max(a.x, b.x) + _bGridReach) / GridCell);
            int z0 = (int)Math.Floor((Math.Min(a.z, b.z) - _bGridReach) / GridCell), z1 = (int)Math.Floor((Math.Max(a.z, b.z) + _bGridReach) / GridCell);
            if ((long)(x1 - x0 + 1) * (z1 - z0 + 1) > 400) { for (int i = 0; i < _bInfo.Length; i++) _near.Add(i); return _near; }
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                    if (_bGrid.TryGetValue(CellKey(x, z), out var list)) _near.AddRange(list);
            return _near;
        }

        // ------------------------------------------------------------------ geometry

        static float SegDistSq(Vec2 a, Vec2 b, Vec2 p)
        {
            float dx = b.x - a.x, dz = b.z - a.z, L = dx * dx + dz * dz;
            float t = L > 1e-6f ? ((p.x - a.x) * dx + (p.z - a.z) * dz) / L : 0;
            t = t < 0 ? 0 : t > 1 ? 1 : t;
            float ex = a.x + dx * t - p.x, ez = a.z + dz * t - p.z;
            return ex * ex + ez * ez;
        }

        static Vec2 ToLocal(Building b, Vec2 p)
        {
            var l = p - b.pos;
            float cs = (float)Math.Cos(-b.rotation), sn = (float)Math.Sin(-b.rotation);
            return new Vec2(l.x * cs - l.z * sn, l.x * sn + l.z * cs);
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

        /// <summary>For tests: does any walking segment of this path cut through a standing building, or step into one
        /// from anywhere but just outside a wall? (why says which.)</summary>
        public bool PathCrossesBuilding(List<Vec2> path) => PathCrossesBuilding(path, out _);

        public bool PathCrossesBuilding(List<Vec2> path, out string why)
        {
            why = "";
            for (int i = 1; i < path.Count; i++)
                foreach (var bd in Buildings)
                {
                    if (!bd.Complete) continue;
                    float hx = bd.size.x * 0.5f, hz = bd.size.z * 0.5f;
                    var la = ToLocal(bd, path[i - 1]); var lb = ToLocal(bd, path[i]);
                    bool ia = Inside(la, hx + WallTest, hz + WallTest), ib = Inside(lb, hx + WallTest, hz + WallTest);
                    if (ia && ib) continue;   // moving about inside one building
                    if (ia || ib)
                    {
                        var o = ia ? lb : la;
                        float ex = Math.Max(0, Math.Abs(o.x) - hx), ez = Math.Max(0, Math.Abs(o.z) - hz);
                        if (ex * ex + ez * ez > (WallClear + 0.6f) * (WallClear + 0.6f))
                        { why = $"step {(ia ? "out of" : "into")} {bd.type}#{bd.id} (leg {i}) from {Math.Sqrt(ex * ex + ez * ez):0.0} m away"; return true; }
                        continue;
                    }
                    if (SegmentHitsBox(la, lb, hx, hz, out _)) { why = $"crosses {bd.type}#{bd.id} (leg {i})"; return true; }
                }
            return false;
        }
    }
}
