using System.Collections.Generic;
using GOA.Sim;
using UnityEngine;

namespace GOA.Game
{
    /// <summary>
    /// The pigeons of the square. They walk about and peck, get out of people's way at the last moment, and when somebody
    /// goes flying they all go up at once. At night they sleep under the chapel roof. Only for the eye: nothing in the
    /// simulation knows about them.
    /// </summary>
    public sealed class Pigeons
    {
        const int Flock = 13;
        static readonly Vector3 Roost = new Vector3(4f, 9.5f, 24f);

        sealed class Bird
        {
            public Vector2 pos, target;
            public Vector3 from, over, to;
            public float yaw, phase, v, wait, graze, wag, age, takes, height, size;
            public bool aloft, home;
            public Color tint;
        }

        readonly List<Bird> _all = new List<Bird>();
        readonly Herd _herd;
        /// <summary>The flock goes up: where from.</summary>
        public System.Action<Vector3> OnFlutter;
        float _quiet;

        public Pigeons(Herd herd)
        {
            _herd = herd;
            for (int i = 0; i < Flock; i++)
            {
                var p = Spot();
                _all.Add(new Bird { pos = p, target = p, yaw = Random.value * 360, wait = Random.Range(0f, 4f), size = 1.55f * Random.Range(0.92f, 1.08f), wag = i, tint = i % 5 == 0 ? new Color(1.28f, 1.25f, 1.2f) : i % 4 == 1 ? new Color(0.86f, 0.74f, 0.66f) : Color.white * Random.Range(0.92f, 1.06f) });
            }
        }

        /// <summary>Somewhere on the paving, not in the well.</summary>
        static Vector2 Spot()
        {
            float a = Random.value * Mathf.PI * 2, r = Mathf.Lerp(2.6f, 6.8f, Mathf.Sqrt(Random.value));
            return new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r);
        }

        /// <summary>A bang, a barrel, a person in the air: whoever pecks nearby is off.</summary>
        public void Scare(Vector3 at, float reach)
        {
            int up = 0; var where = Vector3.zero;
            foreach (var b in _all)
            {
                if (b.aloft || b.home) continue;
                float away = Vector2.Distance(b.pos, new Vector2(at.x, at.z));
                if (away > reach) continue;
                var flee = b.pos - new Vector2(at.x, at.z);
                flee = flee.sqrMagnitude < 0.01f ? Random.insideUnitCircle.normalized : flee.normalized;
                var side = new Vector2(-flee.y, flee.x) * Random.Range(-1f, 1f);
                Fly(b, TerrainBuilder.Ground(b.pos.x, b.pos.y), Spot(), b.pos + (flee + side * 0.8f) * Random.Range(12f, 22f), Random.Range(6.5f, 11f), Random.Range(5.5f, 9f), -away * 0.03f - Random.value * 0.16f);
                up++; where += new Vector3(b.pos.x, 0, b.pos.y);
            }
            if (up < 3 || _quiet > 0) return;
            _quiet = 1.5f;
            OnFlutter?.Invoke(TerrainBuilder.Ground(where.x / up, where.z / up) + Vector3.up);
        }

        void Fly(Bird b, Vector3 from, Vector2 to, Vector2 over, float height, float takes, float delay)
        {
            b.aloft = true; b.home = false; b.age = delay; b.takes = takes; b.height = height;
            b.from = from; b.to = TerrainBuilder.Ground(to.x, to.y); b.over = new Vector3(over.x, 0, over.y);
        }

        /// <param name="people">Where everybody in sight is standing.</param>
        public void Tick(float step, bool night, List<Vector2> people)
        {
            _quiet -= step;
            for (int i = 0; i < _all.Count; i++)
            {
                var b = _all[i];
                if (b.home)
                {
                    if (!night && step > 0 && (b.wait -= step) < 0) Fly(b, Roost, Spot(), new Vector2(Roost.x * 0.6f + Random.Range(-9f, 9f), 9f), 2.5f, Random.Range(3.5f, 5f), 0);
                    continue;
                }
                if (b.aloft) { InTheAir(b, step, night); continue; }
                if (night && step > 0 && Random.value < step * 0.6f)
                {
                    Fly(b, TerrainBuilder.Ground(b.pos.x, b.pos.y), new Vector2(Roost.x, Roost.z), new Vector2(Random.Range(-6f, 12f), 14f), 3f, Random.Range(3.5f, 5f), 0);
                    b.to = Roost;
                    continue;
                }
                // out from under the boots, a few looks a second each
                if (step > 0 && (Time.frameCount + i) % 5 == 0)
                    foreach (var p in people)
                    {
                        var d = b.pos - p;
                        if (d.sqrMagnitude > 1.1f) continue;
                        d = d.sqrMagnitude < 0.001f ? Vector2.right : d.normalized;
                        var side = new Vector2(-d.y, d.x) * Random.Range(-0.8f, 0.8f);
                        var land = Vector2.ClampMagnitude(b.pos + (d + side) * Random.Range(2.2f, 3.4f), 7f);
                        if (land.magnitude < 2.4f) land = land.normalized * 2.6f;
                        Fly(b, TerrainBuilder.Ground(b.pos.x, b.pos.y), land, (b.pos + land) / 2, 0.9f, 0.85f, 0);
                        break;
                    }
                if (!b.aloft) OnFoot(b, step);
            }
        }

        void InTheAir(Bird b, float step, bool night)
        {
            b.age += step;
            float k = Mathf.Clamp01(b.age / b.takes);
            if (k >= 1)
            {
                b.aloft = false; b.pos = b.target = new Vector2(b.to.x, b.to.z); b.wait = Random.Range(0.4f, 3f);
                if (b.to == Roost) { b.home = true; b.wait = Random.Range(0f, 8f); return; }
            }
            Vector3 At(float u)
            {
                float e = u * u * (3 - 2 * u);
                var flat = Vector3.Lerp(Vector3.Lerp(b.from, b.over, e), Vector3.Lerp(b.over, b.to, e), e);
                // (at the very end the sine is a hair below nothing, and a power of that is no number at all)
                flat.y = Mathf.Lerp(b.from.y, b.to.y, e) + b.height * Mathf.Pow(Mathf.Max(0, Mathf.Sin(Mathf.PI * Mathf.Pow(u, 0.72f))), 0.85f);
                return flat;
            }
            var at = At(k);
            if (b.age > 0 && k < 1)
            {
                var ahead = At(Mathf.Min(1, k + 0.02f)) - at;
                if (new Vector2(ahead.x, ahead.z).sqrMagnitude > 1e-6f) b.yaw = Mathf.LerpAngle(b.yaw, Mathf.Atan2(ahead.x, ahead.z) * Mathf.Rad2Deg, Mathf.Clamp01(step * 9f));
                // hard work going up, a glide in the middle, and a flurry before it lands
                bool glide = b.height > 3 && k > 0.45f && k < 0.86f && Mathf.Repeat(b.age * 0.9f + b.wag * 0.37f, 1f) > 0.45f;
                if (glide) b.phase = Mathf.MoveTowards(b.phase, Mathf.Round(b.phase / (2 * Mathf.PI)) * 2 * Mathf.PI, step * 9f); else b.phase += step * 46f;
            }
            _herd.Wing(at, b.yaw, b.phase, b.aloft && b.age > 0, 0, b.size, b.tint);
        }

        void OnFoot(Bird b, float step)
        {
            if (step > 0)
            {
                b.wait -= step; b.wag += step;
                var d = b.target - b.pos;
                bool going = b.wait <= 0 && d.sqrMagnitude > 0.02f;
                if (b.wait <= 0 && !going)
                {
                    b.wait = Random.Range(1f, 4.5f);
                    b.target = Vector2.ClampMagnitude(b.pos + Random.insideUnitCircle * 2.2f, 7f);
                    if (b.target.magnitude < 2.4f) b.target = b.target.normalized * 2.6f;
                }
                b.v = Mathf.MoveTowards(b.v, going ? 0.55f : 0, step * 2f);
                if (going)
                {
                    b.yaw = Mathf.MoveTowardsAngle(b.yaw, Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg, step * 320f);
                    float r = b.yaw * Mathf.Deg2Rad;
                    b.pos += new Vector2(Mathf.Sin(r), Mathf.Cos(r)) * (b.v * step);
                }
                b.phase += b.v * step / 0.17f * Mathf.PI;
                float want = going ? 0 : Mathf.Clamp01(Mathf.Sin(b.wag * 5.2f + b.size * 40f) * 2.6f - 0.4f);
                b.graze = Mathf.MoveTowards(b.graze, want, step * 8f);
            }
            _herd.Walk(Beast.Pigeon, TerrainBuilder.Ground(b.pos.x, b.pos.y), b.yaw, b.phase, Mathf.Clamp01(b.v / 0.55f) * 0.6f, b.graze, 0, b.size, b.tint);
        }
    }
}
