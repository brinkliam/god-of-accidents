using System.Collections.Generic;
using GOA.Sim;
using UnityEngine;

namespace GOA.Game
{
    /// <summary>
    /// The valley's shape: rolling meadows, a flattened village basin, a river carved down from a mountain
    /// waterfall into a southern lake, and a ring of peaks. Heights are a pure function so every system agrees.
    /// </summary>
    public static class TerrainBuilder
    {
        public const float WaterLevel = -0.55f;
        public const float WaterfallZ = 136f;

        static float Hash(int x, int z)
        {
            unchecked
            {
                int h = x * 374761393 + z * 668265263;
                h = (h ^ (h >> 13)) * 1274126177;
                return ((h ^ (h >> 16)) & 0x7fffffff) / (float)0x7fffffff;
            }
        }

        static float Noise(float x, float z)
        {
            int xi = Mathf.FloorToInt(x), zi = Mathf.FloorToInt(z);
            float fx = x - xi, fz = z - zi;
            float u = fx * fx * (3 - 2 * fx), w = fz * fz * (3 - 2 * fz);
            float a = Hash(xi, zi), b = Hash(xi + 1, zi), c = Hash(xi, zi + 1), d = Hash(xi + 1, zi + 1);
            return Mathf.Lerp(Mathf.Lerp(a, b, u), Mathf.Lerp(c, d, u), w) * 2 - 1;
        }

        public static float Fbm(float x, float z, int oct = 4)
        {
            float s = 0, amp = 0.5f, f = 1;
            for (int i = 0; i < oct; i++) { s += Noise(x * f, z * f) * amp; f *= 2.03f; amp *= 0.5f; }
            return s;
        }

        static float Smooth(float e0, float e1, float x)
        {
            float t = Mathf.Clamp01((x - e0) / (e1 - e0));
            return t * t * (3 - 2 * t);
        }

        public static float RiverBedHeight(float z)
        {
            return -1.7f + Smooth(WaterfallZ - 3, WaterfallZ + 3, z) * 15f + Mathf.Max(0, z - WaterfallZ - 3) * 0.32f;
        }

        public static float RiverSurface(float z)
        {
            if (z < WaterfallZ - 3) return WaterLevel;
            return Mathf.Max(WaterLevel, RiverBedHeight(z) + 0.9f);
        }

        /// <summary>
        /// Terrain height at a world position (x, z). Pure and deterministic. The noise is what it costs, so each part of the
        /// valley is only reckoned where it can count: that is half of the work, and the same height to the last digit.
        /// </summary>
        public static float Height(float x, float z)
        {
            float h = Fbm(x * 0.011f, z * 0.011f) * 7f + Fbm(x * 0.045f + 11, z * 0.045f) * 1.1f;

            // mountain rim, highest to the north, with a low pass where the east road leaves
            float r = Mathf.Sqrt(x * x + z * z * 0.92f);
            if (r > 118 || z > 100)
            {
                float rimNoise = Fbm(x * 0.017f + 5, z * 0.017f - 3, 5);
                float rim = Smooth(118, 205, r) * (42 + rimNoise * 34);
                rim += Smooth(100, 190, z) * (30 + rimNoise * 10);
                float pass = Mathf.Exp(-Mathf.Pow((z - 5) / 22f, 2)) * Smooth(95, 150, x);
                rim *= 1 - pass * 0.82f;
                rim += Mathf.Max(0, r - 205) * (0.6f + rimNoise * 0.3f);
                h += Mathf.Max(0, rim);
            }

            // the village basin and its fields are gentle
            float dv = Mathf.Sqrt(x * x / (100f * 100f) + (z + 25) * (z + 25) / (88f * 88f));
            float basin = 1 - Smooth(0.55f, 1.25f, dv);
            if (basin > 0) h = Mathf.Lerp(h, 0.35f + Fbm(x * 0.02f, z * 0.02f) * 0.7f, basin * 0.9f);

            // a gentle rise to the north of the chapel where the cart sits, and the windmill hill
            h += Mathf.Exp(-((x + 2) * (x + 2) + (z - 50) * (z - 50)) / 600f) * 3.2f;
            h += Mathf.Exp(-((x + 10) * (x + 10) + (z + 78) * (z + 78)) / 260f) * 3.0f;

            // river channel
            float rx = VillageLayout.RiverX(z);
            float dr = Mathf.Abs(x - rx);
            float bedH = RiverBedHeight(z);
            float hw = VillageLayout.RiverHalfWidth;
            float channel = Smooth(hw + 5.5f, hw - 1.5f, dr);
            float bank = Smooth(hw + 12f, hw + 2f, dr);
            if (z > WaterfallZ + 3) h = Mathf.Max(h * (1 - bank * 0.2f), bedH + 4f * (1 - channel));
            h = Mathf.Lerp(h, Mathf.Min(h, bedH + 0.8f), bank * 0.7f);
            h = Mathf.Lerp(h, bedH, channel);

            // lake basin (the noise moves its shore by less than six metres)
            float dl = Vector2.Distance(new Vector2(x, z), new Vector2(VillageLayout.LakeCenter.x, VillageLayout.LakeCenter.z));
            if (dl > VillageLayout.LakeRadius + 16) return h;
            float lake = Smooth(VillageLayout.LakeRadius + 10, VillageLayout.LakeRadius - 6, dl + Fbm(x * 0.05f, z * 0.05f) * 6);
            h = Mathf.Lerp(h, -2.8f, lake);
            return h;
        }

        /// <summary>How high the planks of the bridge lie, and how long the ramps at its ends are.</summary>
        public const float BridgeDeck = WaterLevel + 1.075f, BridgeRamp = 4.5f;

        /// <summary>What people, animals and loose things stand on: the ground, or the planks of the bridge.</summary>
        public static float Floor(float x, float z)
        {
            float h = Height(x, z);
            if (h >= BridgeDeck || Mathf.Abs(z) > VillageLayout.BridgeHalfWidth) return h;
            float past = Mathf.Abs(x - VillageLayout.RiverX(0)) - VillageLayout.BridgeHalfLength;
            return past > BridgeRamp ? h : Mathf.Max(h, Mathf.Lerp(BridgeDeck, h, past / BridgeRamp));
        }

        public static Vector3 Ground(float x, float z) => new Vector3(x, Floor(x, z), z);
        public static Vector3 Ground(Vec2 p) => Ground(p.x, p.z);

        public static Vector3 Normal(float x, float z)
        {
            const float e = 0.6f;
            float hx = Height(x + e, z) - Height(x - e, z);
            float hz = Height(x, z + e) - Height(x, z - e);
            return new Vector3(-hx, 2 * e, -hz).normalized;
        }

        // ------------------------------------------------------------------ surface painting

        public struct Paint
        {
            public List<(Vec2 a, Vec2 b)> roads;
            public Vec2 from, to;      // beyond this rectangle there is no road
            public List<FieldRect> fields;
        }

        public static Paint BuildPaint(World w)
        {
            var p = new Paint { roads = new List<(Vec2, Vec2)>(), fields = new List<FieldRect>(VillageLayout.Fields) };
            foreach (var n in w.Nav.nodes)
                foreach (var l in n.links)
                    if (l > n.id) p.roads.Add((n.pos, w.Nav.Node(l).pos));
            p.from = new Vec2(float.MaxValue, float.MaxValue); p.to = new Vec2(float.MinValue, float.MinValue);
            foreach (var (a, b) in p.roads)
            {
                p.from = new Vec2(Mathf.Min(p.from.x, Mathf.Min(a.x, b.x) - 4), Mathf.Min(p.from.z, Mathf.Min(a.z, b.z) - 4));
                p.to = new Vec2(Mathf.Max(p.to.x, Mathf.Max(a.x, b.x) + 4), Mathf.Max(p.to.z, Mathf.Max(a.z, b.z) + 4));
            }
            p.fields.Add(VillageLayout.Pasture);
            return p;
        }

        public static float RoadDistance(in Paint paint, float x, float z)
        {
            var q = new Vec2(x, z);
            float best = 999;
            if (x < paint.from.x || x > paint.to.x || z < paint.from.z || z > paint.to.z) return best;
            foreach (var (a, b) in paint.roads)
            {
                // quick reject
                float minx = Mathf.Min(a.x, b.x) - 4, maxx = Mathf.Max(a.x, b.x) + 4, minz = Mathf.Min(a.z, b.z) - 4, maxz = Mathf.Max(a.z, b.z) + 4;
                if (x < minx || x > maxx || z < minz || z > maxz) continue;
                float d = Vec2.DistanceToSegment(q, a, b, out _);
                if (d < best) best = d;
            }
            return best;
        }

        public static bool InField(in Paint paint, float x, float z, out FieldRect f, out float u, out float v, float pad = 0)
        {
            foreach (var fr in paint.fields)
            {
                float cs = Mathf.Cos(-fr.rotation), sn = Mathf.Sin(-fr.rotation);
                float dx = x - fr.center.x, dz = z - fr.center.z;
                float lx = dx * cs - dz * sn, lz = dx * sn + dz * cs;
                if (Mathf.Abs(lx) <= fr.size.x * 0.5f + pad && Mathf.Abs(lz) <= fr.size.z * 0.5f + pad)
                {
                    f = fr; u = lx / fr.size.x + 0.5f; v = lz / fr.size.z + 0.5f;
                    return true;
                }
            }
            f = default; u = v = 0;
            return false;
        }

        /// <summary>Metres between two rows of crops, and between the furrows they stand on (phones on low get every other row).</summary>
        public static float RowGap => GameSettings.Quality == 0 ? 1.3f : 0.9f;

        /// <summary>
        /// Where a spot is in the nearest ploughed field, for the shader to draw furrows with: rows across, metres to the edge
        /// (less than nothing outside) and how far across. The first is one whole number for each row of crops.
        /// </summary>
        static Vector3 InFurrows(float x, float z)
        {
            var at = new Vector3(0, -9, 0);
            foreach (var f in VillageLayout.Fields)
            {
                float cs = Mathf.Cos(f.rotation), sn = Mathf.Sin(f.rotation), dx = x - f.center.x, dz = z - f.center.z;
                float lx = dx * cs + dz * sn, lz = dz * cs - dx * sn;
                float edge = Mathf.Min(f.size.x * 0.5f - Mathf.Abs(lx), f.size.z * 0.5f - Mathf.Abs(lz));
                if (edge > at.y) at = new Vector3((lz + f.size.z * 0.5f - 1f) / RowGap, edge, lz / f.size.z + 0.5f);
            }
            return at;
        }

        /// <summary>
        /// Colour of the ground and how much of it is living grass (for season tint). Lanes, paving and furrows are not in it
        /// where the shader draws them itself (GoaGround, with the VillageMap): the corners of the mesh are too far apart.
        /// </summary>
        public static Color SurfaceColor(in Paint paint, float x, float z, float h, Vector3 n, out float grass)
        {
            float slope = 1 - n.y;
            float nz = Fbm(x * 0.08f, z * 0.08f);
            float nz2 = Fbm(x * 0.021f + 40, z * 0.021f);
            Color c = Color.Lerp(Palette.GrassB, Palette.GrassA, 0.5f + nz * 0.8f);
            c = Color.Lerp(c, Palette.Meadow, Mathf.Clamp01(nz2 * 1.5f));
            c = Color.Lerp(c, Palette.GrassDry, Mathf.Clamp01((h - 22) / 30f) * 0.45f);
            c = Color.Lerp(c, Palette.Pine * 1.25f, Mathf.Clamp01((h - 6) / 20f) * 0.35f);
            grass = 1;

            // rock on steep or high ground, snow caps on the peaks
            float rock = Mathf.Clamp01((slope - 0.42f) * 3.5f) + Mathf.Clamp01((h - 44) / 18f);
            if (rock > 0) { c = Color.Lerp(c, Color.Lerp(Palette.Rock, Palette.RockDark, 0.5f + nz), Mathf.Clamp01(rock)); grass *= 1 - Mathf.Clamp01(rock); }
            float snow = Mathf.Clamp01((h - 66 + nz * 8) / 8f) * Mathf.Clamp01(n.y * 1.6f);
            if (snow > 0) { c = Color.Lerp(c, Palette.Snow, snow); grass *= 1 - snow; }

            // river banks and lake shore
            float dr = Mathf.Abs(x - VillageLayout.RiverX(z)), hw = VillageLayout.RiverHalfWidth, lake = VillageLayout.LakeRadius;
            float dl = Vec2.Distance(new Vec2(x, z), VillageLayout.LakeCenter);
            // low ground is only wet where there is water nearby: most of the village lies hardly higher than the river
            float wet = Mathf.Max(Smooth(hw + 14, hw + 5, dr), Smooth(lake + 14, lake + 5, dl));
            float shore = Mathf.Max(Smooth(hw + 4, hw, dr), Smooth(WaterLevel + 0.9f, WaterLevel + 0.1f, h) * wet);
            if (shore > 0) { c = Color.Lerp(c, h < WaterLevel + 0.2f ? Palette.Sand : Palette.WetBank, shore * 0.85f); grass *= 1 - shore * 0.8f; }
            if (h < WaterLevel - 0.1f) { c = Color.Lerp(Palette.Sand, Palette.DirtDark, Mathf.Clamp01((WaterLevel - h) / 1.5f)); grass = 0; }

            // the goats' meadow is a little fresher
            if (InField(paint, x, z, out var f, out _, out _))
            {
                bool pasture = f.center.x == VillageLayout.Pasture.center.x && f.center.z == VillageLayout.Pasture.center.z;
                if (pasture) c = Color.Lerp(c, Palette.Meadow, 0.4f); else grass = 0.25f;
            }

            // roads: in colour only where the village map no longer reaches
            float rd = RoadDistance(paint, x, z);
            float roadW = 0.85f + nz * 0.3f;
            float road = Smooth(roadW + 0.9f, roadW, rd);
            if (road > 0)
            {
                c = Color.Lerp(c, Color.Lerp(VillageMap.Earth, VillageMap.EarthDark, 0.35f + nz * 0.4f), road * (1 - VillageMap.Cover(x, z)));
                grass *= 1 - road;
            }
            grass *= 1 - Smooth(7.5f, 5.5f, Mathf.Sqrt(x * x + z * z));
            return c;
        }

        // ------------------------------------------------------------------ mesh

        const float Half = 224f;              // the ground close by goes this far; aligned with the 32 m backdrop tiles
        static int _n;                        // corners along one side of it
        static Color32[] _tint;               // the colour of each, and how much of it is grass
        static float[] _high;
        static Texture2D _tintMap, _highMap;

        /// <summary>The colour and the height of the ground for the graphics chip: the grass looks up there what it grows out of.</summary>
        static void ShowGround()
        {
            if (_tintMap) Object.Destroy(_tintMap);
            if (_highMap) Object.Destroy(_highMap);
            _tintMap = new Texture2D(_n, _n, TextureFormat.RGBA32, false, true) { name = "GroundTint", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            _tintMap.SetPixelData(_tint, 0);
            _tintMap.Apply(false, true);
            var half = new ushort[_high.Length];
            for (int i = 0; i < half.Length; i++) half[i] = Mathf.FloatToHalf(_high[i]);
            _highMap = new Texture2D(_n, _n, TextureFormat.RHalf, false, true) { name = "GroundHeight", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            _highMap.SetPixelData(half, 0);
            _highMap.Apply(false, true);
            Shader.SetGlobalTexture("_GOA_GroundTint", _tintMap);
            Shader.SetGlobalTexture("_GOA_GroundHigh", _highMap);
            Shader.SetGlobalVector("_GOA_GroundArea", new Vector4(-Half, -Half, (_n - 1f) / _n / (Half * 2), 0.5f / _n));
        }

        /// <summary>Whether any grass grows in this square, and between which heights it lies.</summary>
        public static bool Meadow(float x, float z, float reach, out float low, out float high)
        {
            low = float.MaxValue; high = float.MinValue;
            float step = Half * 2 / (_n - 1);
            int x0 = Mathf.Clamp(Mathf.FloorToInt((x - reach + Half) / step), 0, _n - 1), x1 = Mathf.Clamp(Mathf.CeilToInt((x + reach + Half) / step), 0, _n - 1);
            int z0 = Mathf.Clamp(Mathf.FloorToInt((z - reach + Half) / step), 0, _n - 1), z1 = Mathf.Clamp(Mathf.CeilToInt((z + reach + Half) / step), 0, _n - 1);
            bool any = false;
            for (int j = z0; j <= z1; j++)
                for (int i = x0; i <= x1; i++)
                {
                    int k = j * _n + i;
                    low = Mathf.Min(low, _high[k]); high = Mathf.Max(high, _high[k]);
                    any |= _tint[k].a > 110;
                }
            return any;
        }

        public static List<GameObject> Build(World w, Transform parent, Material mat, float detail = 1f)
        {
            var paint = BuildPaint(w);
            var result = new List<GameObject>();
            const float half = Half;
            float step = 1.5f / detail;
            int chunks = 8;
            float chunkSize = half * 2 / chunks;
            int per = Mathf.CeilToInt(chunkSize / step);
            _n = chunks * per + 1; _tint = new Color32[_n * _n]; _high = new float[_n * _n];
            for (int cz = 0; cz < chunks; cz++)
                for (int cx = 0; cx < chunks; cx++)
                {
                    float x0 = -half + cx * chunkSize, z0 = -half + cz * chunkSize;
                    var go = BuildGrid(paint, x0, z0, chunkSize, per, mat, parent, $"Terrain_{cx}_{cz}", false, cx * per, cz * per);
                    result.Add(go);
                }
            ShowGround();
            // distant backdrop ring of mountains so the world never ends at a hard edge
            float outer = 640f;
            int ringRes = 40;
            float ringStep = outer * 2 / ringRes;
            for (int rz = 0; rz < ringRes; rz++)
                for (int rx = 0; rx < ringRes; rx++)
                {
                    float x0 = -outer + rx * ringStep, z0 = -outer + rz * ringStep;
                    if (x0 >= -half - 0.1f && x0 + ringStep <= half + 0.1f && z0 >= -half - 0.1f && z0 + ringStep <= half + 0.1f) continue;
                    // only tiles fully outside the detailed square
                    if (x0 + ringStep > -half && x0 < half && z0 + ringStep > -half && z0 < half) continue;
                    result.Add(BuildGrid(paint, x0, z0, ringStep, 3, mat, parent, $"Backdrop_{rx}_{rz}", true));
                }

            return result;
        }

        static GameObject BuildGrid(in Paint paint, float x0, float z0, float size, int per, Material mat, Transform parent, string name, bool far = false, int atX = 0, int atZ = 0)
        {
            int vn = per + 1;
            var verts = new Vector3[vn * vn];
            var norms = new Vector3[vn * vn];
            var cols = new Color[vn * vn];
            var uvs = new Vector4[vn * vn];
            float step = size / per;
            for (int j = 0; j < vn; j++)
                for (int i = 0; i < vn; i++)
                {
                    float x = x0 + i * step, z = z0 + j * step;
                    float h = Height(x, z);
                    var nrm = Normal(x, z);
                    int k = j * vn + i;
                    verts[k] = new Vector3(x, h, z);
                    norms[k] = nrm;
                    cols[k] = SurfaceColor(paint, x, z, h, nrm, out float grass);
                    cols[k].a = 0;
                    if (!far)
                    {
                        int g = (atZ + j) * _n + atX + i;
                        _high[g] = h;
                        _tint[g] = new Color(cols[k].r, cols[k].g, cols[k].b, grass);
                    }
                    var field = far ? new Vector3(0, -9, 0) : InFurrows(x, z);
                    uvs[k] = new Vector4(grass, field.x, field.y, field.z);
                }
            var tris = new int[per * per * 6];
            int t = 0;
            for (int j = 0; j < per; j++)
                for (int i = 0; i < per; i++)
                {
                    int a = j * vn + i, b = a + 1, c = a + vn, d = c + 1;
                    // alternate diagonals for a more natural facet pattern
                    if (((i + j) & 1) == 0) { tris[t++] = a; tris[t++] = c; tris[t++] = d; tris[t++] = a; tris[t++] = d; tris[t++] = b; }
                    else { tris[t++] = a; tris[t++] = c; tris[t++] = b; tris[t++] = b; tris[t++] = c; tris[t++] = d; }
                }
            var mesh = new Mesh { name = name };
            if (verts.Length > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices = verts; mesh.normals = norms; mesh.colors = cols; mesh.SetUVs(0, uvs); mesh.triangles = tris;
            mesh.RecalculateBounds();
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = far ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On;
            mr.receiveShadows = true;
            return go;
        }

#if UNITY_EDITOR
        /// <summary>Colours the ground that is already there again, to try out a palette while the game runs.</summary>
        public static void Repaint(World w, Transform parent)
        {
            var paint = BuildPaint(w);
            foreach (var mf in parent.GetComponentsInChildren<MeshFilter>())
            {
                if (!mf.name.StartsWith("Terrain_") && !mf.name.StartsWith("Backdrop_")) continue;
                var m = mf.sharedMesh; var v = m.vertices; var n = m.normals; var c = new Color[v.Length];
                bool near = mf.name.StartsWith("Terrain_");
                float step = Half * 2 / (_n - 1);
                for (int i = 0; i < v.Length; i++)
                {
                    c[i] = SurfaceColor(paint, v[i].x, v[i].z, v[i].y, n[i], out float grass);
                    if (near) _tint[Mathf.RoundToInt((v[i].z + Half) / step) * _n + Mathf.RoundToInt((v[i].x + Half) / step)] = new Color(c[i].r, c[i].g, c[i].b, grass);
                    c[i].a = 0;
                }
                m.colors = c;
            }
            ShowGround();
        }
#endif

        /// <summary>March a ray against the height field. Returns false if it never hits the ground.</summary>
        /// <summary>
        /// Where on the village a finger points: like <see cref="Raycast"/>, but it stays on the planks of the bridge and on the
        /// water instead of reaching through them.
        /// </summary>
        public static bool Touch(Ray ray, out Vector3 hit)
        {
            if (ray.direction.y < -0.02f)
            {
                var deck = ray.GetPoint((BridgeDeck - ray.origin.y) / ray.direction.y);
                if (VillageLayout.OnBridge(new Vec2(deck.x, deck.z))) { hit = deck; return true; }
            }
            if (!Raycast(ray, out hit)) return false;
            float water = RiverSurface(hit.z);
            if (hit.y < water && ray.direction.y < -0.02f && Roller.IsWater(hit.x, hit.z)) hit = ray.GetPoint((water - ray.origin.y) / ray.direction.y);
            return true;
        }

        public static bool Raycast(Ray ray, out Vector3 hit, float maxDist = 1500)
        {
            hit = default;
            float t = 0, stepLen = 1.5f;
            Vector3 prev = ray.origin;
            float prevDiff = prev.y - Height(prev.x, prev.z);
            if (prevDiff < 0) return false;
            while (t < maxDist)
            {
                t += stepLen;
                var p = ray.GetPoint(t);
                float diff = p.y - Height(p.x, p.z);
                if (diff <= 0)
                {
                    // refine
                    float lo = t - stepLen, hi = t;
                    for (int i = 0; i < 10; i++)
                    {
                        float mid = (lo + hi) * 0.5f;
                        var q = ray.GetPoint(mid);
                        if (q.y - Height(q.x, q.z) > 0) lo = mid; else hi = mid;
                    }
                    hit = ray.GetPoint(hi);
                    return true;
                }
                stepLen = Mathf.Clamp(diff * 0.5f, 0.4f, 8f);
            }
            return false;
        }
    }
}
