using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GOA.Game
{
    /// <summary>
    /// The meadow: soft tufts that take their colour from the ground they stand on, lean with the wind in long waves and keep
    /// off lanes, floors and furrows. One patch of tufts is drawn again and again, turned a little differently each time; the
    /// rest happens in GOA/Grass on the graphics chip, so a village needs neither the time nor the memory to plant it.
    /// </summary>
    public sealed class Grass
    {
        const float Cell = 16f, Reach = 132f;
        static readonly Vector2 Middle = new Vector2(0, -14);
        /// <summary>Tufts to a square metre where the camera is near, and how many blades each has.</summary>
        const float PerMetre = 2.5f;
        const int Blades = 7;
        // up to here every tuft of a patch may be needed; beyond, a mesh with only the first of them will do
        const float Near = 38f, Far = 175f;
        static readonly float[] Shares = { 1f, 0.38f, 0.13f }, From = { 0, Near / 0.6f, Near / 0.35f };

        struct Patch { public Matrix4x4 at; public Bounds bounds; }

        readonly List<Patch> _patches = new List<Patch>();
        readonly Matrix4x4[][] _batch = { new Matrix4x4[128], new Matrix4x4[128], new Matrix4x4[128] };
        readonly int[] _count = new int[3];
        readonly Mesh[] _mesh = new Mesh[3];
        Material _mat;
        float _share = -1;

        /// <summary>How many patches the last picture needed.</summary>
        public int Drawn { get; private set; }

        /// <summary>Finds out where there is any grass at all. The ground must have been built before.</summary>
        public Grass()
        {
            int n = Mathf.CeilToInt(Reach / Cell);
            for (int j = -n; j < n; j++)
                for (int i = -n; i < n; i++)
                {
                    float x = Middle.x + (i + 0.5f) * Cell, z = Middle.y + (j + 0.5f) * Cell;
                    if ((x - Middle.x) * (x - Middle.x) + (z - Middle.y) * (z - Middle.y) > Reach * Reach) continue;
                    if (!TerrainBuilder.Meadow(x, z, Cell * 0.5f, out float low, out float high)) continue;
                    var b = new Bounds(); b.SetMinMax(new Vector3(x - Cell * 0.5f - 0.6f, low - 0.2f, z - Cell * 0.5f - 0.6f), new Vector3(x + Cell * 0.5f + 0.6f, high + 1.1f, z + Cell * 0.5f + 0.6f));
                    _patches.Add(new Patch { at = Matrix4x4.TRS(new Vector3(x, 0, z), Quaternion.Euler(0, 90 * ((i * 7 + j * 3) & 3), 0), Vector3.one), bounds = b });
                }
        }

        void Prepare(float share)
        {
            if (share == _share) return;
            _share = share;
            _mat ??= new Material(Mats.GrassShader) { name = "GOA_Grass", enableInstancing = true };
            _mat.SetFloat("_Near", Near); _mat.SetFloat("_Far", Far); _mat.SetFloat("_Share", share);
            for (int i = 0; i < 3; i++) { if (_mesh[i]) Object.Destroy(_mesh[i]); _mesh[i] = Tufts(Shares[i] * share); }
        }

        /// <summary>
        /// A square of tufts, standing where an endless even sequence puts them: the first tenth of them is spread just as
        /// evenly as all of them are. A blade is one triangle, seen from both sides.
        /// </summary>
        static Mesh Tufts(float share)
        {
            int all = Mathf.RoundToInt(Cell * Cell * PerMetre), n = Mathf.Max(1, Mathf.CeilToInt(all * share));
            var rng = new System.Random(4711);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            var v = new Vector3[n * Blades * 3]; var uv = new Vector4[v.Length]; var tri = new int[v.Length];
            int k = 0;
            for (int i = 0; i < n; i++)
            {
                var at = new Vector3((Mathf.Repeat(0.5f + i * 0.7548776662f, 1) - 0.5f) * Cell, 0, (Mathf.Repeat(0.5f + i * 0.5698402910f, 1) - 0.5f) * Cell);
                float turn = (i + 0.5f) / all, spin = R(0, 6.28f), size = R(0.8f, 1.2f);
                for (int b = 0; b < Blades; b++)
                {
                    float a = spin + b * 6.2832f / Blades + R(-0.35f, 0.35f), chance = R(0, 1);
                    var outward = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    float facing = a + 1.5708f + R(-0.6f, 0.6f);
                    var side = new Vector2(Mathf.Cos(facing), Mathf.Sin(facing)) * (R(0.045f, 0.058f) * size);
                    var foot = outward * (R(0.02f, 0.15f) * size);
                    var top = foot + outward * (R(0.05f, 0.2f) * size);
                    float h = R(0.2f, 0.4f) * size;
                    void Corner(Vector2 off, float y) { v[k] = new Vector3(at.x, y, at.z); uv[k] = new Vector4(off.x, off.y, turn, chance); tri[k] = k; k++; }
                    Corner(foot - side, 0); Corner(top, h); Corner(foot + side, 0);
                }
            }
            var m = new Mesh { name = "Tufts" };
            if (v.Length > 65000) m.indexFormat = IndexFormat.UInt32;
            m.vertices = v; m.SetUVs(0, uv); m.triangles = tri;
            m.bounds = new Bounds(Vector3.zero, new Vector3(Cell + 2, 200, Cell + 2));   // the heights come from the ground
            m.UploadMeshData(true);
            return m;
        }

        /// <param name="share">1 on High, less where there is less to spare.</param>
        public void Draw(Camera cam, Plane[] planes, float share)
        {
            Prepare(share);
            var eye = cam.transform.position;
            Drawn = 0;
            var rp = new RenderParams(_mat) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = true, worldBounds = new Bounds(new Vector3(Middle.x, 0, Middle.y), Vector3.one * 400) };
            for (int i = 0; i < 3; i++) _count[i] = 0;
            foreach (var p in _patches)
            {
                float d = Mathf.Sqrt(p.bounds.SqrDistance(eye));
                if (d > Far || !GeometryUtility.TestPlanesAABB(planes, p.bounds)) continue;
                int l = d < From[1] ? 0 : d < From[2] ? 1 : 2;
                _batch[l][_count[l]++] = p.at;
                Drawn++;
                if (_count[l] == _batch[l].Length) Flush(rp, l);
            }
            for (int l = 0; l < 3; l++) Flush(rp, l);
        }

        void Flush(in RenderParams rp, int l)
        {
            if (_count[l] > 0) Graphics.RenderMeshInstanced(rp, _mesh[l], 0, _batch[l], _count[l]);
            _count[l] = 0;
        }
    }
}
