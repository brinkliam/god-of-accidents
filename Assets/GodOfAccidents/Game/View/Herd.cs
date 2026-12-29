using System;
using System.Collections.Generic;
using GOA.Sim;
using UnityEngine;

namespace GOA.Game
{
    /// <summary>Everything small that lives, rolls or falls out of the sky and is not a person.</summary>
    public enum Beast { Sheep, Goat, Pig, Cow, Dog, Hen, Frog, Barrel, Coin, Hat, Melon, MelonHalf, Pigeon }

    /// <summary>Rounded little bodies. Each corner knows which limb it belongs to, so the shader can make it walk.</summary>
    sealed class BeastKit
    {
        readonly List<Vector3> _v = new List<Vector3>(), _n = new List<Vector3>();
        readonly List<Color> _c = new List<Color>();
        readonly List<Vector4> _limb = new List<Vector4>();
        readonly List<int> _t = new List<int>();
        Vector4 _part;
        /// <summary>Paints by place instead of by ring (patches on a cow).</summary>
        public Func<Vector3, Color, Color> Paint;
        /// <summary>How much of each animal's own tint the next shapes take.</summary>
        public float Tinted = 1;

        public BeastKit Part(int part, float pivotY = 0, float pivotZ = 0, float weight = 1) { _part = new Vector4(part, pivotY, pivotZ, weight); return this; }

        public static (Vector3 at, float rx, float ry) R(float x, float y, float z, float rx, float ry = -1) => (new Vector3(x, y, z), rx, ry < 0 ? rx : ry);

        /// <summary>A soft tube through rings, rounded off at both ends.</summary>
        public BeastKit Tube(Color from, Color to, int sides, float round, params (Vector3 at, float rx, float ry)[] rings)
        {
            int first = _v.Count, count = rings.Length;
            for (int i = 0; i < count; i++)
            {
                var dir = (rings[Mathf.Min(count - 1, i + 1)].at - rings[Mathf.Max(0, i - 1)].at).normalized;
                var right = Vector3.right - dir * dir.x;
                right = right.sqrMagnitude < 0.05f ? Vector3.forward : right.normalized;
                var up = Vector3.Cross(dir, right);
                var col = Color.Lerp(from, to, i / (float)(count - 1));
                for (int j = 0; j < sides; j++)
                {
                    float a = j * Mathf.PI * 2 / sides;
                    Corner(rings[i].at + right * (Mathf.Cos(a) * rings[i].rx) + up * (Mathf.Sin(a) * rings[i].ry), col);
                }
            }
            for (int i = 0; i + 1 < count; i++)
                for (int j = 0; j < sides; j++)
                {
                    int a = first + i * sides + j, d = first + i * sides + (j + 1) % sides, b = a + sides, c = d + sides;
                    Face(a, d, b); Face(d, c, b);
                }
            // the ends
            var d0 = (rings[0].at - rings[1].at).normalized; var d1 = (rings[count - 1].at - rings[count - 2].at).normalized;
            int p0 = _v.Count; Corner(rings[0].at + d0 * (Mathf.Min(rings[0].rx, rings[0].ry) * round), from);
            int p1 = _v.Count; Corner(rings[count - 1].at + d1 * (Mathf.Min(rings[count - 1].rx, rings[count - 1].ry) * round), to);
            int last = first + (count - 1) * sides;
            for (int j = 0; j < sides; j++) { Face(p0, first + (j + 1) % sides, first + j); Face(p1, last + j, last + (j + 1) % sides); }
            return this;
        }

        /// <summary>An egg, or with some bump a tuft of wool.</summary>
        public BeastKit Ball(Vector3 at, Vector3 r, Color col, int sides = 10, int rings = 6, float bump = 0, int seed = 1)
        {
            int first = _v.Count;
            for (int i = 0; i <= rings; i++)
            {
                float v = i / (float)rings * Mathf.PI, y = -Mathf.Cos(v), s = Mathf.Sin(v);
                for (int j = 0; j < sides; j++)
                {
                    float a = (j + (i % 2) * 0.5f) * Mathf.PI * 2 / sides;
                    float k = 1 + bump * (Mathf.Repeat(Mathf.Sin((i * 31 + j * 17 + seed * 7) * 12.9898f) * 43758.55f, 1f) * 2 - 1);
                    if (i == 0 || i == rings) { k = 1; }
                    Corner(at + new Vector3(Mathf.Cos(a) * s * r.x, y * r.y, Mathf.Sin(a) * s * r.z) * k, col * (0.94f + 0.06f * y));
                }
            }
            for (int i = 0; i < rings; i++)
                for (int j = 0; j < sides; j++)
                {
                    int a = first + i * sides + j, d = first + i * sides + (j + 1) % sides, b = a + sides, c = d + sides;
                    if (i % 2 == 0) { Face(a, b, d); Face(d, b, c); } else { Face(a, b, c); Face(a, c, d); }
                }
            return this;
        }

        /// <summary>A pair of the same thing, left and right.</summary>
        public BeastKit Both(Action<float> build) { build(-1); build(1); return this; }

        public BeastKit Leg(int part, float x, float z, float hip, float thick, float thin, Color coat, Color hoof, float bend = 0)
        {
            Part(part, hip, z);
            Tube(coat, coat * 0.92f, 7, 0.6f, R(x, hip + thick * 0.4f, z, thick * 0.8f, thick), R(x, hip * 0.72f, z, thick * 0.9f, thick * 0.95f), R(x, hip * 0.42f, z + bend, thin), R(x, hip * 0.13f, z, thin * 0.92f));
            float t = Tinted; Tinted = 0;
            Tube(hoof, hoof, 7, 0.1f, R(x, hip * 0.14f, z + thin * 0.1f, thin * 1.05f), R(x, 0.0f, z + thin * 0.3f, thin * 1.35f, thin * 1.5f));
            Tinted = t;
            return this;
        }

        void Corner(Vector3 p, Color c)
        {
            if (Paint != null) c = Paint(p, c);
            c.a = Tinted;
            _v.Add(p); _n.Add(Vector3.zero); _c.Add(c); _limb.Add(_part);
        }

        void Face(int a, int b, int c)
        {
            _t.Add(a); _t.Add(b); _t.Add(c);
            var n = Vector3.Cross(_v[b] - _v[a], _v[c] - _v[a]);
            _n[a] += n; _n[b] += n; _n[c] += n;
        }

        public Mesh ToMesh(string name)
        {
            for (int i = 0; i < _n.Count; i++) _n[i] = _n[i].sqrMagnitude > 1e-14f ? _n[i].normalized : Vector3.up;
            var m = new Mesh { name = name };
            m.SetVertices(_v); m.SetNormals(_n); m.SetColors(_c); m.SetUVs(0, _limb); m.SetTriangles(_t, 0);
            var b = m.bounds; b.Expand(0.8f); m.bounds = b;
            return m;
        }
    }

    /// <summary>
    /// The animals of Thistlewick: they wander, graze and scratch about on their own (nothing in the simulation depends on
    /// them), and lend their bodies to anything the player sets loose. Everything here is drawn in a handful of draw calls.
    /// </summary>
    public sealed class Herd
    {
        sealed class Animal
        {
            public Beast kind; public Vector2 pos, target; public float yaw, speed, v, phase, graze, grazeWant, wait, size, wag, bolt;
            public Color tint; public Func<Vector2> roam;
        }

        static readonly Mesh[] _meshes = new Mesh[Enum.GetValues(typeof(Beast)).Length];
        readonly List<Animal> _animals = new List<Animal>();
        readonly int[] _away = new int[_meshes.Length];
        readonly Crowd _crowd;

        public Herd()
        {
            var shader = Resources.Load<Shader>("Shaders/GOA_Beast");
            _crowd = new Crowd(new Material(shader) { name = "GOA_Beast", enableInstancing = true });
        }

        // ------------------------------------------------------------------ bodies

        static readonly Color Dark = new Color(0.17f, 0.15f, 0.15f), Horn = new Color(0.80f, 0.74f, 0.62f), Pink = new Color(0.95f, 0.68f, 0.64f), Orange = new Color(0.95f, 0.62f, 0.18f);

        public static Mesh MeshOf(Beast b) => _meshes[(int)b] ? _meshes[(int)b] : _meshes[(int)b] = Build(b);

        static Mesh Build(Beast b)
        {
            var k = new BeastKit();
            (Vector3, float, float) R(float x, float y, float z, float rx, float ry = -1) => BeastKit.R(x, y, z, rx, ry);
            void Eyes(float x, float y, float z, float r) { k.Tinted = 0; k.Both(s => k.Ball(new Vector3(s * x, y, z), Vector3.one * r, Dark, 6, 4)); k.Tinted = 1; }
            switch (b)
            {
                case Beast.Sheep:
                {
                    var wool = new Color(0.96f, 0.94f, 0.89f); var face = new Color(0.24f, 0.21f, 0.20f);
                    k.Part(0).Ball(new Vector3(0, 0.62f, -0.03f), new Vector3(0.33f, 0.30f, 0.46f), wool, 13, 9, 0.09f, 3)
                        .Ball(new Vector3(0, 0.71f, 0.27f), new Vector3(0.23f, 0.22f, 0.22f), wool, 10, 7, 0.08f, 5)
                        .Ball(new Vector3(0, 0.66f, -0.37f), new Vector3(0.25f, 0.23f, 0.18f), wool, 10, 7, 0.08f, 8);
                    k.Tinted = 0;
                    k.Part(5, 0.72f, 0.32f).Tube(face, face, 9, 0.7f, R(0, 0.85f, 0.42f, 0.09f, 0.10f), R(0, 0.81f, 0.54f, 0.10f), R(0, 0.73f, 0.68f, 0.068f, 0.07f), R(0, 0.69f, 0.75f, 0.05f));
                    k.Both(s => k.Ball(new Vector3(s * 0.145f, 0.82f, 0.49f), new Vector3(0.075f, 0.024f, 0.042f), face * 1.15f, 7, 4));
                    k.Both(s => k.Ball(new Vector3(s * 0.082f, 0.815f, 0.60f), Vector3.one * 0.020f, Color.white, 6, 4));
                    k.Tinted = 1;
                    k.Ball(new Vector3(0, 0.93f, 0.44f), new Vector3(0.125f, 0.08f, 0.12f), wool, 9, 5, 0.12f, 9);
                    k.Part(6, 0.66f, -0.5f).Ball(new Vector3(0, 0.63f, -0.55f), new Vector3(0.06f, 0.11f, 0.055f), wool, 7, 5, 0.1f, 4);
                    k.Tinted = 0;
                    k.Leg(1, -0.14f, 0.22f, 0.42f, 0.055f, 0.036f, face, Dark).Leg(2, 0.14f, 0.22f, 0.42f, 0.055f, 0.036f, face, Dark).Leg(3, -0.14f, -0.28f, 0.42f, 0.06f, 0.036f, face, Dark).Leg(4, 0.14f, -0.28f, 0.42f, 0.06f, 0.036f, face, Dark);
                    break;
                }
                case Beast.Goat:
                {
                    var coat = new Color(0.97f, 0.94f, 0.88f);
                    k.Part(0).Tube(coat, coat, 11, 0.7f, R(0, 0.60f, -0.44f, 0.10f, 0.12f), R(0, 0.60f, -0.34f, 0.16f, 0.175f), R(0, 0.575f, -0.10f, 0.185f, 0.205f), R(0, 0.59f, 0.14f, 0.172f, 0.20f), R(0, 0.64f, 0.30f, 0.125f, 0.17f));
                    k.Part(5, 0.62f, 0.28f).Tube(coat, coat, 9, 0.5f, R(0, 0.64f, 0.26f, 0.11f, 0.14f), R(0, 0.79f, 0.38f, 0.076f, 0.098f), R(0, 0.94f, 0.45f, 0.070f, 0.082f));
                    k.Tube(coat, coat * 0.9f, 9, 0.8f, R(0, 1.00f, 0.40f, 0.058f), R(0, 0.985f, 0.49f, 0.084f, 0.088f), R(0, 0.92f, 0.62f, 0.060f, 0.064f), R(0, 0.87f, 0.72f, 0.046f, 0.044f));
                    k.Both(s => k.Ball(new Vector3(s * 0.135f, 0.985f, 0.43f), new Vector3(0.085f, 0.026f, 0.042f), coat * 0.9f, 7, 4));
                    Eyes(0.073f, 0.985f, 0.535f, 0.018f);
                    k.Tinted = 0;
                    k.Both(s => k.Tube(Horn, Horn * 0.7f, 6, 0.4f, R(s * 0.035f, 1.05f, 0.44f, 0.026f), R(s * 0.052f, 1.17f, 0.38f, 0.021f), R(s * 0.078f, 1.24f, 0.27f, 0.014f), R(s * 0.095f, 1.24f, 0.18f, 0.006f)));
                    k.Tinted = 1;
                    k.Tube(coat * 0.85f, coat * 0.8f, 6, 0.4f, R(0, 0.845f, 0.68f, 0.026f), R(0, 0.71f, 0.66f, 0.006f));
                    k.Part(6, 0.68f, -0.44f).Tube(coat, coat, 6, 0.6f, R(0, 0.67f, -0.44f, 0.034f), R(0, 0.80f, -0.53f, 0.018f));
                    k.Leg(1, -0.095f, 0.22f, 0.50f, 0.055f, 0.030f, coat, Dark).Leg(2, 0.095f, 0.22f, 0.50f, 0.055f, 0.030f, coat, Dark).Leg(3, -0.095f, -0.32f, 0.52f, 0.062f, 0.030f, coat, Dark, -0.03f).Leg(4, 0.095f, -0.32f, 0.52f, 0.062f, 0.030f, coat, Dark, -0.03f);
                    break;
                }
                case Beast.Pig:
                {
                    k.Part(0).Tube(Pink, Pink, 12, 0.8f, R(0, 0.48f, -0.50f, 0.13f, 0.14f), R(0, 0.49f, -0.40f, 0.215f, 0.225f), R(0, 0.47f, -0.10f, 0.255f, 0.265f), R(0, 0.47f, 0.20f, 0.24f, 0.25f), R(0, 0.51f, 0.36f, 0.19f, 0.20f));
                    k.Part(5, 0.52f, 0.32f).Tube(Pink, Pink, 11, 0.4f, R(0, 0.55f, 0.30f, 0.16f, 0.17f), R(0, 0.56f, 0.46f, 0.165f, 0.165f), R(0, 0.51f, 0.60f, 0.11f), R(0, 0.485f, 0.67f, 0.08f, 0.072f));
                    var snout = new Color(0.86f, 0.50f, 0.50f);
                    k.Tube(snout, snout, 10, 0.05f, R(0, 0.482f, 0.66f, 0.088f, 0.078f), R(0, 0.480f, 0.715f, 0.086f, 0.076f));
                    k.Tinted = 0; k.Both(s => k.Ball(new Vector3(s * 0.03f, 0.483f, 0.718f), new Vector3(0.013f, 0.02f, 0.01f), Dark, 5, 3)); k.Tinted = 1;
                    k.Both(s => k.Ball(new Vector3(s * 0.12f, 0.70f, 0.47f), new Vector3(0.06f, 0.075f, 0.022f), snout, 7, 5));
                    Eyes(0.115f, 0.60f, 0.555f, 0.018f);
                    k.Part(6, 0.55f, -0.52f).Tube(Pink, snout, 6, 0.5f, R(0, 0.55f, -0.52f, 0.020f), R(0.035f, 0.60f, -0.57f, 0.017f), R(0.0f, 0.635f, -0.58f, 0.015f), R(-0.03f, 0.60f, -0.60f, 0.012f), R(0.0f, 0.57f, -0.63f, 0.008f));
                    k.Leg(1, -0.13f, 0.24f, 0.32f, 0.075f, 0.050f, Pink, Dark).Leg(2, 0.13f, 0.24f, 0.32f, 0.075f, 0.050f, Pink, Dark).Leg(3, -0.13f, -0.32f, 0.32f, 0.085f, 0.050f, Pink, Dark).Leg(4, 0.13f, -0.32f, 0.32f, 0.085f, 0.050f, Pink, Dark);
                    break;
                }
                case Beast.Cow:
                {
                    var white = new Color(0.97f, 0.95f, 0.91f); var patch = new Color(0.46f, 0.29f, 0.19f);
                    k.Paint = (p, c) => c.r > 0.96f && Mathf.PerlinNoise(p.x * 1.7f + 5.2f, p.z * 2.1f + p.y * 1.3f + 3.1f) > 0.52f ? patch : c;
                    k.Part(0).Tube(white, white, 16, 0.7f, R(0, 1.05f, -0.82f, 0.17f, 0.20f), R(0, 1.07f, -0.70f, 0.28f, 0.31f), R(0, 1.03f, -0.48f, 0.325f, 0.36f), R(0, 1.00f, -0.22f, 0.345f, 0.40f), R(0, 0.98f, 0.06f, 0.34f, 0.41f), R(0, 1.00f, 0.32f, 0.31f, 0.40f), R(0, 1.07f, 0.56f, 0.23f, 0.33f));
                    k.Part(5, 1.10f, 0.52f).Tube(white, white, 11, 0.4f, R(0, 1.10f, 0.48f, 0.20f, 0.28f), R(0, 1.22f, 0.68f, 0.155f, 0.21f), R(0, 1.33f, 0.82f, 0.13f, 0.15f));
                    k.Tube(white, Pink, 11, 0.7f, R(0, 1.43f, 0.80f, 0.10f, 0.10f), R(0, 1.40f, 0.92f, 0.135f, 0.135f), R(0, 1.30f, 1.08f, 0.10f, 0.11f), R(0, 1.21f, 1.21f, 0.098f, 0.085f));
                    k.Paint = null;
                    k.Both(s => k.Ball(new Vector3(s * 0.22f, 1.42f, 0.84f), new Vector3(0.11f, 0.035f, 0.055f), patch, 7, 4));
                    Eyes(0.122f, 1.40f, 0.975f, 0.024f);
                    k.Tinted = 0; k.Both(s => k.Tube(Horn, Horn, 6, 0.4f, R(s * 0.07f, 1.52f, 0.85f, 0.028f), R(s * 0.16f, 1.58f, 0.86f, 0.022f), R(s * 0.20f, 1.68f, 0.88f, 0.008f))); k.Tinted = 1;
                    k.Part(0).Ball(new Vector3(0, 0.63f, -0.42f), new Vector3(0.15f, 0.11f, 0.17f), Pink, 9, 5);
                    k.Part(6, 1.2f, -0.86f).Tube(white, white, 6, 0.4f, R(0, 1.20f, -0.86f, 0.03f), R(0, 0.95f, -0.93f, 0.022f), R(0, 0.68f, -0.92f, 0.018f)).Ball(new Vector3(0, 0.60f, -0.92f), new Vector3(0.045f, 0.09f, 0.045f), patch, 7, 5);
                    k.Leg(1, -0.19f, 0.36f, 0.82f, 0.11f, 0.062f, white * 0.95f, Dark).Leg(2, 0.19f, 0.36f, 0.82f, 0.11f, 0.062f, white * 0.95f, Dark).Leg(3, -0.19f, -0.58f, 0.86f, 0.13f, 0.064f, white * 0.95f, Dark, -0.05f).Leg(4, 0.19f, -0.58f, 0.86f, 0.13f, 0.064f, white * 0.95f, Dark, -0.05f);
                    break;
                }
                case Beast.Dog:
                {
                    var coat = new Color(0.86f, 0.62f, 0.38f); var white = new Color(0.97f, 0.94f, 0.88f);
                    k.Part(0).Tube(coat, coat, 10, 0.7f, R(0, 0.43f, -0.30f, 0.068f, 0.075f), R(0, 0.44f, -0.21f, 0.10f, 0.11f), R(0, 0.43f, 0.0f, 0.105f, 0.12f), R(0, 0.45f, 0.18f, 0.115f, 0.14f), R(0, 0.49f, 0.27f, 0.08f, 0.10f));
                    k.Ball(new Vector3(0, 0.40f, 0.22f), new Vector3(0.085f, 0.09f, 0.075f), white, 8, 5);
                    k.Part(5, 0.50f, 0.24f).Tube(coat, coat, 9, 0.4f, R(0, 0.50f, 0.23f, 0.082f, 0.095f), R(0, 0.62f, 0.32f, 0.066f, 0.07f));
                    k.Ball(new Vector3(0, 0.69f, 0.36f), new Vector3(0.09f, 0.088f, 0.10f), coat, 10, 7).Tube(white, white, 8, 0.7f, R(0, 0.665f, 0.41f, 0.052f, 0.048f), R(0, 0.65f, 0.53f, 0.036f, 0.032f));
                    k.Both(s => k.Ball(new Vector3(s * 0.088f, 0.69f, 0.33f), new Vector3(0.022f, 0.075f, 0.042f), coat * 0.62f, 7, 5));
                    Eyes(0.045f, 0.715f, 0.438f, 0.014f);
                    k.Tinted = 0; k.Ball(new Vector3(0, 0.662f, 0.558f), Vector3.one * 0.019f, Dark, 6, 4); k.Tinted = 1;
                    k.Part(6, 0.48f, -0.30f, 1.3f).Tube(coat, white, 7, 0.6f, R(0, 0.47f, -0.30f, 0.030f), R(0, 0.59f, -0.41f, 0.028f), R(0, 0.70f, -0.44f, 0.014f));
                    k.Leg(1, -0.06f, 0.17f, 0.38f, 0.042f, 0.026f, coat, white).Leg(2, 0.06f, 0.17f, 0.38f, 0.042f, 0.026f, coat, white).Leg(3, -0.06f, -0.22f, 0.39f, 0.050f, 0.026f, coat, white, -0.03f).Leg(4, 0.06f, -0.22f, 0.39f, 0.050f, 0.026f, coat, white, -0.03f);
                    break;
                }
                case Beast.Hen:
                {
                    var feather = new Color(0.97f, 0.93f, 0.86f); var red = new Color(0.86f, 0.20f, 0.16f);
                    k.Part(0).Ball(new Vector3(0, 0.27f, 0), new Vector3(0.125f, 0.12f, 0.175f), feather, 10, 7);
                    k.Tube(feather, feather * 0.72f, 8, 0.6f, R(0, 0.31f, -0.11f, 0.075f, 0.07f), R(0, 0.42f, -0.20f, 0.045f, 0.075f), R(0, 0.50f, -0.24f, 0.02f, 0.05f));
                    k.Both(s => k.Ball(new Vector3(s * 0.115f, 0.285f, -0.02f), new Vector3(0.028f, 0.075f, 0.125f), feather * 0.86f, 8, 5));
                    k.Part(5, 0.33f, 0.09f, 1.15f).Tube(feather, feather, 8, 0.5f, R(0, 0.31f, 0.09f, 0.075f, 0.08f), R(0, 0.44f, 0.15f, 0.043f)).Ball(new Vector3(0, 0.49f, 0.17f), new Vector3(0.048f, 0.05f, 0.055f), feather, 8, 6);
                    k.Tinted = 0;
                    k.Ball(new Vector3(0, 0.555f, 0.165f), new Vector3(0.012f, 0.035f, 0.045f), red, 6, 4).Ball(new Vector3(0, 0.437f, 0.215f), new Vector3(0.012f, 0.026f, 0.014f), red, 5, 4);
                    k.Tube(Orange, Orange, 6, 0.3f, R(0, 0.49f, 0.215f, 0.018f), R(0, 0.482f, 0.268f, 0.004f));
                    k.Both(s => k.Ball(new Vector3(s * 0.040f, 0.505f, 0.198f), Vector3.one * 0.010f, Dark, 5, 3));
                    for (int s = 0; s < 2; s++)
                    {
                        float x = s == 0 ? -0.05f : 0.05f;
                        k.Part(1 + s, 0.17f, 0.0f).Tube(Orange, Orange, 5, 0.2f, R(x, 0.18f, 0, 0.014f), R(x, 0.02f, 0, 0.011f)).Tube(Orange, Orange, 5, 0.3f, R(x, 0.012f, -0.035f, 0.010f), R(x, 0.010f, 0.06f, 0.012f));
                    }
                    break;
                }
                case Beast.Pigeon:
                {
                    var grey = new Color(0.70f, 0.72f, 0.79f); var dark = new Color(0.40f, 0.42f, 0.49f); var neck = new Color(0.34f, 0.50f, 0.47f); var foot = new Color(0.86f, 0.44f, 0.40f);
                    k.Part(0).Tube(grey, grey, 9, 0.6f, R(0, 0.150f, -0.13f, 0.042f, 0.036f), R(0, 0.162f, -0.05f, 0.074f, 0.070f), R(0, 0.175f, 0.05f, 0.078f, 0.080f), R(0, 0.205f, 0.115f, 0.054f, 0.064f));
                    k.Tube(grey, dark, 7, 0.1f, R(0, 0.152f, -0.12f, 0.040f, 0.020f), R(0, 0.132f, -0.27f, 0.060f, 0.010f));
                    k.Part(5, 0.21f, 0.10f).Tube(neck, neck, 8, 0.4f, R(0, 0.205f, 0.10f, 0.050f, 0.056f), R(0, 0.275f, 0.135f, 0.034f)).Ball(new Vector3(0, 0.302f, 0.15f), new Vector3(0.037f, 0.037f, 0.044f), dark, 8, 6);
                    k.Tinted = 0;
                    k.Tube(Dark, Dark, 5, 0.3f, R(0, 0.298f, 0.185f, 0.012f), R(0, 0.288f, 0.226f, 0.004f));
                    k.Both(s => k.Ball(new Vector3(s * 0.031f, 0.309f, 0.168f), Vector3.one * 0.008f, Orange, 5, 3));
                    for (int s = 0; s < 2; s++) { float x = s == 0 ? -0.034f : 0.034f; k.Part(1 + s, 0.11f, 0.01f).Tube(foot, foot, 5, 0.2f, R(x, 0.115f, 0.01f, 0.010f), R(x, 0.012f, 0.012f, 0.009f)).Tube(foot, foot, 5, 0.3f, R(x, 0.009f, -0.022f, 0.008f), R(x, 0.008f, 0.046f, 0.010f)); }
                    k.Tinted = 1;
                    k.Both(s => k.Part(s < 0 ? 7 : 8, 0.2f, 0, 0.055f).Tube(grey * 0.94f, dark, 7, 0.2f, R(s * 0.050f, 0.205f, 0.015f, 0.082f, 0.016f), R(s * 0.170f, 0.210f, -0.005f, 0.078f, 0.012f), R(s * 0.310f, 0.206f, -0.055f, 0.032f, 0.007f)));
                    break;
                }
                case Beast.Frog:
                {
                    var green = new Color(0.42f, 0.80f, 0.28f); var pale = new Color(0.80f, 0.92f, 0.52f);
                    k.Part(0).Ball(new Vector3(0, 0.105f, 0), new Vector3(0.135f, 0.09f, 0.175f), green, 11, 7).Ball(new Vector3(0, 0.075f, 0.055f), new Vector3(0.115f, 0.065f, 0.125f), pale, 9, 5);
                    k.Both(s => k.Ball(new Vector3(s * 0.066f, 0.19f, 0.10f), new Vector3(0.043f, 0.046f, 0.043f), green, 8, 5));
                    k.Both(s => k.Ball(new Vector3(s * 0.145f, 0.07f, -0.075f), new Vector3(0.052f, 0.055f, 0.10f), green * 0.92f, 8, 5));
                    k.Both(s => k.Ball(new Vector3(s * 0.175f, 0.016f, 0.02f), new Vector3(0.042f, 0.014f, 0.085f), green * 0.85f, 7, 4));
                    k.Both(s => k.Tube(green, green * 0.85f, 6, 0.5f, R(s * 0.085f, 0.09f, 0.10f, 0.028f), R(s * 0.115f, 0.012f, 0.145f, 0.024f)));
                    k.Tinted = 0; k.Both(s => k.Ball(new Vector3(s * 0.078f, 0.197f, 0.134f), new Vector3(0.022f, 0.026f, 0.016f), Dark, 6, 4));
                    break;
                }
                case Beast.Barrel:
                {
                    var wood = new Color(0.72f, 0.48f, 0.28f); var iron = new Color(0.33f, 0.33f, 0.36f);
                    k.Paint = (p, c) => c.r > 0.5f && Mathf.Repeat(Mathf.Atan2(p.y, p.z) / (Mathf.PI * 2) * 16f + 0.25f, 2f) < 1f ? c * 0.84f : c;
                    k.Part(0).Tube(wood, wood, 16, 0f, R(-0.52f, 0, 0, 0.345f), R(-0.27f, 0, 0, 0.425f), R(0, 0, 0, 0.45f), R(0.27f, 0, 0, 0.425f), R(0.52f, 0, 0, 0.345f));
                    k.Both(s => k.Tube(wood * 1.12f, wood * 1.12f, 16, 0f, R(s * 0.47f, 0, 0, 0.32f), R(s * 0.505f, 0, 0, 0.32f)));
                    k.Paint = null; k.Tinted = 0;
                    k.Both(s => k.Tube(iron, iron, 16, 0f, R(s * 0.31f - 0.035f, 0, 0, 0.434f), R(s * 0.31f + 0.035f, 0, 0, 0.434f)));
                    k.Both(s => k.Tube(iron, iron, 16, 0f, R(s * 0.49f - 0.03f, 0, 0, 0.366f), R(s * 0.49f + 0.03f, 0, 0, 0.366f)));
                    break;
                }
                case Beast.Coin:
                    k.Part(0).Tube(new Color(1f, 0.90f, 0.45f), new Color(1f, 0.90f, 0.45f), 14, 0f, R(0, -0.02f, 0, 0.16f), R(0, 0.02f, 0, 0.16f)).Tube(new Color(0.95f, 0.72f, 0.24f), new Color(0.95f, 0.72f, 0.24f), 14, 0f, R(0, -0.026f, 0, 0.10f), R(0, 0.026f, 0, 0.10f));
                    break;
                case Beast.Hat:
                {
                    var straw = new Color(0.95f, 0.80f, 0.46f);
                    k.Part(0).Tube(straw, straw, 14, 0f, R(0, 0, 0, 0.27f), R(0, 0.022f, 0, 0.255f)).Tube(straw, straw * 1.04f, 12, 0.35f, R(0, 0.01f, 0, 0.135f), R(0, 0.10f, 0, 0.125f), R(0, 0.14f, 0, 0.09f));
                    k.Tinted = 0; k.Tube(new Color(0.72f, 0.22f, 0.20f), new Color(0.72f, 0.22f, 0.20f), 12, 0f, R(0, 0.02f, 0, 0.141f), R(0, 0.052f, 0, 0.139f));
                    break;
                }
                case Beast.Melon:
                {
                    var rind = new Color(0.45f, 0.72f, 0.30f);
                    k.Paint = (p, c) => Mathf.Repeat(Mathf.Atan2(p.x, p.z) / (Mathf.PI * 2) * 14f + 0.2f * Mathf.Sin(p.y * 30f), 2f) < 1f ? c * 0.55f : c;
                    k.Part(0).Ball(Vector3.zero, new Vector3(0.24f, 0.22f, 0.24f), rind, 14, 8);
                    break;
                }
                default:   // half a melon, cut side up
                {
                    var rind = new Color(0.36f, 0.60f, 0.24f); var flesh = new Color(0.95f, 0.30f, 0.27f);
                    k.Part(0).Tube(rind, rind, 14, 0.4f, R(0, -0.15f, 0, 0.13f), R(0, -0.08f, 0, 0.21f), R(0, 0, 0, 0.24f)).Tube(new Color(0.90f, 0.93f, 0.72f), new Color(0.90f, 0.93f, 0.72f), 14, 0f, R(0, -0.02f, 0, 0.238f), R(0, 0.006f, 0, 0.238f)).Tube(flesh, flesh, 14, 0.15f, R(0, 0, 0, 0.208f), R(0, 0.012f, 0, 0.206f));
                    k.Tinted = 0;
                    for (int i = 0; i < 7; i++) { float a = i * 0.9f, r = 0.07f + 0.09f * (i % 2); k.Ball(new Vector3(Mathf.Cos(a) * r, 0.03f, Mathf.Sin(a) * r), new Vector3(0.012f, 0.006f, 0.018f), Dark, 5, 3); }
                    break;
                }
            }
            return k.ToMesh("GOA_" + b);
        }

        // ------------------------------------------------------------------ drawing one

        /// <summary>Animals grow with the camera's distance just as people do, so both stay readable side by side.</summary>
        static float SizeAt(Vector3 at) => CitizenView.Chunk(Vector3.Distance(at, CitizenView.CameraPos));

        /// <param name="stride">0 standing, about 0.45 a walk, 1 a gallop.</param>
        public void Walk(Beast b, Vector3 at, float yaw, float phase, float stride, float graze, float wag, float size, Color tint)
        {
            float s = size * SizeAt(at);
            var a = new Vector4(phase, stride, graze, wag);
            tint.a = 0;
            _crowd.Add(MeshOf(b), Matrix4x4.TRS(at, Quaternion.Euler(0, yaw, 0), Vector3.one * s), a, tint, default, b != Beast.Hen && b != Beast.Pigeon);
            CitizenView.Sprites?.Shadow(at, (b == Beast.Cow ? 0.75f : b == Beast.Hen ? 0.2f : b == Beast.Pigeon ? 0.13f : 0.42f) * s, 0.36f);
        }

        /// <summary>A bird: in the air it beats its wings and leans into the climb, on the ground they are tucked in.</summary>
        public void Wing(Vector3 at, float yaw, float beat, bool aloft, float graze, float size, Color tint)
        {
            float s = size * SizeAt(at);
            tint.a = 0;
            _crowd.Add(MeshOf(Beast.Pigeon), Matrix4x4.TRS(at, Quaternion.Euler(aloft ? -14f : 0, yaw, 0), Vector3.one * s), new Vector4(0, aloft ? 2 : 0, graze, beat), tint, default, false);
        }

        /// <summary>A thing without legs, turned any way you like.</summary>
        public void Thing(Beast b, Vector3 at, Quaternion turn, float size, Color tint, bool shadow = true)
        {
            tint.a = 0;
            _crowd.Add(MeshOf(b), Matrix4x4.TRS(at, turn, Vector3.one * size), default, tint, default, shadow);
        }

        public static float Stride(Beast b) => b switch { Beast.Cow => 1.5f, Beast.Hen => 0.28f, Beast.Pig => 0.75f, Beast.Dog => 0.75f, _ => 0.95f };

        // ------------------------------------------------------------------ the ones that live here

        static readonly Color[] GoatCoats = { new Color(1f, 1f, 1f), new Color(0.72f, 0.50f, 0.34f), new Color(0.52f, 0.50f, 0.50f), new Color(0.92f, 0.80f, 0.62f) };
        static readonly Color[] HenCoats = { new Color(1f, 1f, 1f), new Color(0.80f, 0.46f, 0.26f), new Color(0.92f, 0.72f, 0.44f) };
        public static Color Coat(Beast b, int i) => b == Beast.Goat ? GoatCoats[((i % 4) + 4) % 4] : b == Beast.Hen ? HenCoats[((i % 3) + 3) % 3] : Color.Lerp(Color.white, new Color(0.90f, 0.86f, 0.82f), ((i * 37) % 10) / 10f);

        public void Settle()
        {
            _animals.Clear();
            var pa = VillageLayout.Pasture;
            Vector2 InPasture()
            {
                float x = UnityEngine.Random.Range(-0.42f, 0.42f) * pa.size.x, z = UnityEngine.Random.Range(-0.42f, 0.42f) * pa.size.z;
                float cs = Mathf.Cos(pa.rotation), sn = Mathf.Sin(pa.rotation);
                return new Vector2(pa.center.x + x * cs - z * sn, pa.center.z + x * sn + z * cs);
            }
            Func<Vector2> Around(float x, float z, float r) => () => new Vector2(x, z) + UnityEngine.Random.insideUnitCircle * r;
            void Some(Beast b, int n, float speed, float size, Func<Vector2> roam)
            {
                for (int i = 0; i < n; i++)
                    _animals.Add(new Animal { kind = b, pos = roam(), target = roam(), yaw = UnityEngine.Random.value * 360, speed = speed * UnityEngine.Random.Range(0.85f, 1.15f), size = size * UnityEngine.Random.Range(0.92f, 1.08f), tint = Coat(b, i), roam = roam, wait = UnityEngine.Random.Range(0f, 6f), wag = i });
            }
            Some(Beast.Sheep, 8, 0.7f, 1.12f, InPasture);
            Some(Beast.Goat, 4, 0.9f, 1.1f, InPasture);
            Some(Beast.Cow, 2, 0.6f, 1.05f, InPasture);
            Some(Beast.Pig, 3, 0.6f, 1.1f, Around(-17.5f, -28.5f, 3.2f));    // rooting about beside the barn yard
            Some(Beast.Hen, 5, 0.6f, 1.25f, Around(-27f, 8.4f, 3.4f));       // by the granary door
            Some(Beast.Hen, 4, 0.6f, 1.25f, Around(-19f, -20.5f, 2.6f));     // under the haystack
            Some(Beast.Dog, 1, 1.9f, 1.2f, Around(1f, 3.5f, 6f));            // round the well, in everybody's way
        }

        /// <summary>So many of these are off causing trouble, so they are not at home.</summary>
        public void Away(Beast b, int n) => _away[(int)b] = n;
        public void AllHome() => Array.Clear(_away, 0, _away.Length);

        /// <summary>Something comes rolling or flying: whoever is near runs, to a place where they live that is further away from it.</summary>
        public void Scare(Vector3 from, float reach)
        {
            var at = new Vector2(from.x, from.z);
            foreach (var a in _animals)
            {
                if (a.bolt > 0.8f || (a.pos - at).sqrMagnitude > reach * reach) continue;
                float best = -1;
                for (int i = 0; i < 5; i++) { var p = a.roam(); float d = (p - at).sqrMagnitude; if (d > best) { best = d; a.target = p; } }
                a.bolt = 1.8f; a.wait = 0; a.grazeWant = 0;
            }
        }

        public void Begin() => _crowd.Begin();
        public void Draw() => _crowd.Draw();

        public void Tick(float step, bool night)
        {
            var left = (int[])_away.Clone();
            foreach (var a in _animals)
            {
                if (left[(int)a.kind] > 0) { left[(int)a.kind]--; a.wait = 1; continue; }
                Wander(a, step, night);
                var at = TerrainBuilder.Ground(a.pos.x, a.pos.y);
                Walk(a.kind, at, a.yaw, a.phase, a.bolt > 0 ? 1f : Mathf.Clamp01(a.v / a.speed) * 0.5f, a.graze, a.wag, a.size, a.tint);
            }
        }

        void Wander(Animal a, float step, bool night)
        {
            if (step <= 0) return;
            a.wag += step * (a.kind == Beast.Dog ? 11f : a.graze > 0.5f ? 2.2f : 1.2f);
            a.wait -= step;
            var d = a.target - a.pos;
            bool going = a.wait <= 0 && d.sqrMagnitude > 0.05f;
            if (a.wait <= 0 && !going)
            {
                a.wait = UnityEngine.Random.Range(2.5f, a.kind == Beast.Hen || a.kind == Beast.Dog ? 5f : 11f) * (night ? 4f : 1f);
                a.grazeWant = a.kind == Beast.Dog ? 0 : UnityEngine.Random.value < 0.8f ? 1 : 0;
                a.target = a.roam();
            }
            a.bolt -= step;
            float full = a.bolt > 0 ? Mathf.Max(3.4f, a.speed * 4) : a.speed;
            a.v = Mathf.MoveTowards(a.v, going ? full : 0, step * full * 2.5f);
            if (going)
            {
                float want = Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg;
                a.yaw = Mathf.MoveTowardsAngle(a.yaw, want, step * (a.bolt > 0 ? 520f : 170f));
                float off = Mathf.Abs(Mathf.DeltaAngle(a.yaw, want));
                float r = a.yaw * Mathf.Deg2Rad;
                a.pos += new Vector2(Mathf.Sin(r), Mathf.Cos(r)) * (a.v * step * Mathf.Clamp01(1.2f - off / 90f));
            }
            a.phase += a.v * step / (Stride(a.kind) * a.size) * Mathf.PI * 2f;
            // hens peck, everyone else keeps their nose down for a while
            float down = going ? 0 : a.grazeWant * (a.kind == Beast.Hen ? Mathf.Clamp01(Mathf.Sin(a.wag * 2.3f) * 2.4f) : 1f);
            a.graze = Mathf.MoveTowards(a.graze, down, step * (a.kind == Beast.Hen ? 7f : 1.5f));
        }
    }
}
