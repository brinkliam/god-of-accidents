using System;
using System.Collections.Generic;

namespace GOA.Sim
{
    /// <summary>
    /// Walking around buildings. A walk into or out of a building goes through the wall nearest its target (its door,
    /// for a door point), and any leg that would cut through a building is replaced by the shortest way round:
    /// a small search over building corners (a metre clear of the walls, pushed further out where neighbours crowd in)
    /// in which every leg is clear. Routes between the same two points repeat all day, so results are cached for as long
    /// as the set of standing buildings is unchanged; so is which corner can see which. Every cache is a pure function of
    /// that state, so replays match. This runs for every walk of every villager: re-time it (SimBench) when it changes.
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
            var boxes = _boxes;
            for (int n = 0; n < _boxCount; n++)
            {
                ref var x = ref boxes[n];
                float dx = p.x - x.x, dz = p.z - x.z;
                if (dx > x.r || dx < -x.r || dz > x.r || dz < -x.r) continue;
                if (Inside(new Vec2(dx * x.cs + dz * x.sn, -dx * x.sn + dz * x.cs), x.hx, x.hz)) return x.index;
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
            float minX = Math.Min(a.x, b.x), maxX = Math.Max(a.x, b.x), minZ = Math.Min(a.z, b.z), maxZ = Math.Max(a.z, b.z);
            var boxes = _boxes;
            for (int n = 0; n < _boxCount; n++)
            {
                ref var x = ref boxes[n];
                if (x.x + x.r < minX || x.x - x.r > maxX || x.z + x.r < minZ || x.z - x.r > maxZ) continue;
                if (SegDistSq(a, b, new Vec2(x.x, x.z)) > x.r2) continue;
                ref var bi = ref _bInfo[x.index];
                var la = LocalOf(ref bi, a); var lb = LocalOf(ref bi, b);
                if (Inside(la, bi.hx, bi.hz) || Inside(lb, bi.hx, bi.hz)) continue;
                if (SegmentHitsBox(la, lb, bi.hx, bi.hz, out _)) return true;
            }
            return false;
        }

        [Cache] readonly Dictionary<(int, int, int, int), Vec2[]> _detours = new Dictionary<(int, int, int, int), Vec2[]>();
        [Cache] readonly List<int> _area = new List<int>();

        // scratch for the search, reused so a walk allocates only its own route
        [Cache] Vec2[] _nPos = new Vec2[64];
        [Cache] int[] _nCorner = new int[64], _nPrev = new int[64];
        [Cache] float[] _nDist = new float[64], _nLeft = new float[64];
        [Cache] byte[] _nState = new byte[64];

        /// <summary>The shortest way from a to b round the buildings in between (b included, a not).</summary>
        Vec2[] Detour(Vec2 a, Vec2 b)
        {
            var key = (BitConverter.SingleToInt32Bits(a.x), BitConverter.SingleToInt32Bits(a.z), BitConverter.SingleToInt32Bits(b.x), BitConverter.SingleToInt32Bits(b.z));
            if (_detours.TryGetValue(key, out var hit)) return hit;
            if (_detours.Count > 20000) _detours.Clear();
            // most walks have one building in the way: go round its nearer side if that is clear
            var route = AroundFirst(a, b) ?? Search(a, b);
            _detours[key] = route;
            return route;
        }

        /// <summary>Shortest path over the corners of every standing building around the walk (A*, a straight line being the
        /// least that can be left). A leg counts only if it is clear of every building; it is tested only when it could
        /// still be part of the answer.</summary>
        Vec2[] Search(Vec2 a, Vec2 b)
        {
            const float pad = 8f;
            _area.Clear();
            _area.AddRange(NearSegment(new Vec2(Math.Min(a.x, b.x) - pad, Math.Min(a.z, b.z) - pad), new Vec2(Math.Max(a.x, b.x) + pad, Math.Max(a.z, b.z) + pad)));
            int N = 2, need = 2 + _area.Count * 4;
            if (_nPos.Length < need)
            {
                int size = Math.Max(need, _nPos.Length * 2);
                _nPos = new Vec2[size]; _nCorner = new int[size]; _nPrev = new int[size]; _nDist = new float[size]; _nLeft = new float[size]; _nState = new byte[size];
            }
            _nPos[0] = a; _nCorner[0] = -1; _nPos[1] = b; _nCorner[1] = -1;
            for (int n = 0; n < _area.Count; n++)
            {
                int i = _area[n];
                if (!_standing[i]) continue;
                Corners(i);
                for (int k = 0; k < 4; k++)
                {
                    int c = i * 4 + k;
                    if (_cornerExtra[c] < 0) continue;
                    _nPos[N] = _cornerPos[c]; _nCorner[N] = c; N++;
                }
            }
            for (int i = 0; i < N; i++) { _nDist[i] = float.MaxValue; _nPrev[i] = -1; _nState[i] = 0; _nLeft[i] = Vec2.Distance(_nPos[i], b); }
            _nDist[0] = 0; _nState[0] = 1;

            while (true)
            {
                int u = -1; float best = float.MaxValue;
                for (int i = 0; i < N; i++) if (_nState[i] == 1 && _nDist[i] + _nLeft[i] < best) { best = _nDist[i] + _nLeft[i]; u = i; }
                if (u < 0 || u == 1) break;
                _nState[u] = 2;
                // the goal first: once there is a way through, longer legs need no testing
                for (int step = 0; step < N; step++)
                {
                    int v = step == 0 ? 1 : step == 1 ? 0 : step;
                    if (_nState[v] == 2) continue;
                    float d = _nDist[u] + Vec2.Distance(_nPos[u], _nPos[v]);
                    if (d > _nDist[v] || d + _nLeft[v] > _nDist[1] + 0.01f) continue;
                    if (d == _nDist[v])
                    {
                        // equally short: keep the one reached through the nearer point, so the order of the search never matters
                        int p = _nPrev[v];
                        if (p < 0 || _nDist[u] > _nDist[p] || (_nDist[u] == _nDist[p] && u > p)) continue;
                    }
                    if (NodesBlocked(u, v)) continue;
                    _nDist[v] = d; _nPrev[v] = u; _nState[v] = 1;
                }
            }

            if (_nPrev[1] < 0) return new[] { b };   // boxed in: walk straight rather than stand still
            int len = 0;
            for (int v = 1; v != 0; v = _nPrev[v]) len++;
            var route = new Vec2[len];
            for (int v = 1; v != 0; v = _nPrev[v]) route[--len] = _nPos[v];
            return route;
        }

        bool NodesBlocked(int u, int v)
        {
            int cu = _nCorner[u], cv = _nCorner[v];
            return cu >= 0 && cv >= 0 ? CornersBlocked(cu, cv) : Blocked(_nPos[u], _nPos[v]);
        }

        // Every building's four corners (a metre clear of the walls, pushed further out where a neighbour crowds in), and
        // whether each can see each other. Worked out the first time they are asked for, forgotten when a building goes up or down.
        [Cache] Vec2[] _cornerPos = new Vec2[0];
        [Cache] sbyte[] _cornerExtra = new sbyte[0];
        [Cache] byte[] _cornersKnown = new byte[0];
        [Cache] byte[] _sight = new byte[0];

        void ForgetSight()
        {
            int c = Buildings.Count * 4;
            if (_cornerPos.Length != c) { _cornerPos = new Vec2[c]; _cornerExtra = new sbyte[c]; _cornersKnown = new byte[Buildings.Count]; _sight = new byte[c * c]; }
            else { Array.Clear(_cornersKnown, 0, _cornersKnown.Length); Array.Clear(_sight, 0, _sight.Length); }
        }

        /// <summary>Work out the corners of a building: how far out each is pushed (0-4 m), or -1 if there is no room for it.</summary>
        void Corners(int i)
        {
            if (_cornersKnown[i] != 0) return;
            _cornersKnown[i] = 1;
            float cx = _bInfo[i].hx - WallTest + WallClear, cz = _bInfo[i].hz - WallTest + WallClear;
            for (int k = 0; k < 4; k++)
            {
                float sx = k == 0 || k == 3 ? 1 : -1, sz = k < 2 ? 1 : -1;
                _cornerExtra[i * 4 + k] = -1;
                for (float extra = 0; extra <= 4f; extra += 1f)
                {
                    var c = WorldOf(ref _bInfo[i], new Vec2(sx * (cx + extra), sz * (cz + extra)));
                    if (Containing(c) >= 0) continue;
                    _cornerPos[i * 4 + k] = c; _cornerExtra[i * 4 + k] = (sbyte)extra;
                    break;
                }
            }
        }

        bool CornersBlocked(int c, int d)
        {
            int i = c * _cornerPos.Length + d;
            if (_sight[i] == 0) _sight[i] = Blocked(_cornerPos[c], _cornerPos[d]) ? (byte)2 : (byte)1;
            return _sight[i] == 2;
        }

        Vec2[] AroundFirst(Vec2 a, Vec2 b)
        {
            int first = -1; float bestT = float.MaxValue;
            for (int n = 0; n < _boxCount; n++)
            {
                ref var x = ref _boxes[n];
                if (SegDistSq(a, b, new Vec2(x.x, x.z)) > x.r2) continue;
                ref var bi = ref _bInfo[x.index];
                var la = LocalOf(ref bi, a); var lb = LocalOf(ref bi, b);
                if (Inside(la, bi.hx, bi.hz) || Inside(lb, bi.hx, bi.hz)) continue;
                if (SegmentHitsBox(la, lb, bi.hx, bi.hz, out float t) && t < bestT) { bestT = t; first = x.index; }
            }
            if (first < 0) return null;
            Corners(first);
            int f = first * 4;
            for (int k = 0; k < 4; k++) if (_cornerExtra[f + k] != 0) return null;   // crowded: leave it to the full search
            int ia = 0, ib = 0;
            for (int k = 1; k < 4; k++)
            {
                if (Vec2.Distance(_cornerPos[f + k], a) < Vec2.Distance(_cornerPos[f + ia], a)) ia = k;
                if (Vec2.Distance(_cornerPos[f + k], b) < Vec2.Distance(_cornerPos[f + ib], b)) ib = k;
            }
            int bestDir = 0; float bestLen = float.MaxValue;
            for (int dir = 1; dir <= 3; dir += 2)
            {
                float len = Vec2.Distance(a, _cornerPos[f + ia]);
                if (Blocked(a, _cornerPos[f + ia])) break;   // both ways round start with this leg
                bool ok = true; int k = ia;
                while (k != ib && ok)
                {
                    int next = (k + dir) % 4;
                    len += Vec2.Distance(_cornerPos[f + k], _cornerPos[f + next]);
                    ok = !CornersBlocked(f + k, f + next);
                    k = next;
                }
                if (!ok) continue;
                len += Vec2.Distance(_cornerPos[f + ib], b);
                if (len < bestLen && !Blocked(_cornerPos[f + ib], b)) { bestLen = len; bestDir = dir; }
            }
            if (bestDir == 0) return null;
            int count = 2; for (int k = ia; k != ib; k = (k + bestDir) % 4) count++;
            var way = new Vec2[count];
            for (int n = 0, k = ia; n < count - 1; n++, k = (k + bestDir) % 4) way[n] = _cornerPos[f + k];
            way[count - 1] = b;
            return way;
        }

        // ------------------------------------------------------------------ building cache

        // a coarse grid of buildings so a walk only looks at the few beside it, with each building's rotation
        // and size cached (they never change once placed); rebuilt when buildings are added
        struct BInfo { public Building b; public float cs, sn, hx, hz, r2; }
        // the standing buildings alone, packed for the wall tests, in grid order (so the first match is always the same one)
        struct Box { public float x, z, r, r2, cs, sn, hx, hz; public int index; }
        [Cache] Box[] _boxes = new Box[0];
        [Cache] int _boxCount;
        [Cache] int[] _gridOrder = new int[0];
        const float GridCell = 12f;
        [Cache] readonly Dictionary<long, List<int>> _bGrid = new Dictionary<long, List<int>>();
        [Cache] readonly List<int> _near = new List<int>();
        [Cache] BInfo[] _bInfo = new BInfo[0];
        [Cache] bool[] _standing = new bool[0];
        [Cache] long _standingHash = -1;
        [Cache] int _bGridCount = -1;
        [Cache] float _bGridReach;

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
            if (h == _standingHash) return;
            _standingHash = h;
            _detours.Clear();
            _boxCount = 0;
            foreach (int i in _gridOrder)
            {
                if (!_standing[i]) continue;
                ref var bi = ref _bInfo[i];
                _boxes[_boxCount++] = new Box { x = bi.b.pos.x, z = bi.b.pos.z, r = (float)Math.Sqrt(bi.r2) + 0.01f, r2 = bi.r2, cs = bi.cs, sn = bi.sn, hx = bi.hx, hz = bi.hz, index = i };
            }
            ForgetSight();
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
            _boxes = new Box[Buildings.Count]; _boxCount = 0;
            _gridOrder = new int[Buildings.Count];
            for (int i = 0; i < _gridOrder.Length; i++) _gridOrder[i] = i;
            int Cell(float v) => (int)Math.Floor(v / GridCell);
            Array.Sort(_gridOrder, (i, j) =>
            {
                int c = Cell(Buildings[i].pos.x).CompareTo(Cell(Buildings[j].pos.x));
                if (c == 0) c = Cell(Buildings[i].pos.z).CompareTo(Cell(Buildings[j].pos.z));
                return c != 0 ? c : i.CompareTo(j);
            });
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
