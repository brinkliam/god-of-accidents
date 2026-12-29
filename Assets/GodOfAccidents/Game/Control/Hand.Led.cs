using System.Collections.Generic;
using GOA.Sim;
using UnityEngine;

namespace GOA.Game
{
    /// <summary>
    /// What comes after the finger: cross bees out of a broken hive, goats out of an open gate. As long as the finger is down
    /// they are led by it, wherever it goes; by themselves they find somebody. And everything the hand has to do with is drawn here.
    /// </summary>
    public sealed partial class Hand
    {
        sealed class Cloud { public Prop hive; public Vector3 at, v; public float left; public readonly Dictionary<int, float> met = new Dictionary<int, float>(); }
        Cloud _bees;

        sealed class Goat { public Vector3 at, v; public float yaw, phase, left, wait, stuck, looks; public int id; public bool home; public List<Vec2> way; public Vector3? corner; }
        readonly List<Goat> _goats = new List<Goat>();
        readonly Dictionary<int, float> _butted = new Dictionary<int, float>();
        Prop _gate; Vector3 _gateAt;

        const float BeesStay = 10f, GoatsStay = 15f;

        /// <summary>Something with legs or wings is out, and goes where the finger goes. (Goats on their way home have had enough.)</summary>
        bool Following { get { if (_bees != null) return true; foreach (var g in _goats) if (!g.home) return true; return false; } }

        void SendBees(Prop hive, Vector3 at) => _bees = new Cloud { hive = hive, at = at + Vector3.up * 0.6f, left = BeesStay };

        void LetOut(Prop gate, Vector3 at)
        {
            _gate = gate; _gateAt = at; _butted.Clear(); _goats.Clear();
            var inside = new Vector3(VillageLayout.Pasture.center.x, 0, VillageLayout.Pasture.center.z) - at; inside.y = 0; inside.Normalize();
            for (int i = 0; i < 4; i++)
                _goats.Add(new Goat { id = i, at = at + inside * (1.5f + i * 1.3f) + new Vector3(inside.z, 0, -inside.x) * ((i % 2) - 0.5f), yaw = Mathf.Atan2(-inside.x, -inside.z) * Mathf.Rad2Deg, left = GoatsStay + i * 0.4f });
        }

        /// <summary>Whom to go for when no finger shows the way: the nearest person who is still standing.</summary>
        bool Nearest(Vector3 at, float reach, Dictionary<int, float> met, out Vector3 to)
        {
            float best = reach; to = default; float now = Time.unscaledTime;
            foreach (var v in View.InSight)
            {
                if (v.Down || (met.TryGetValue(v.citizenId, out float when) && now < when)) continue;
                float d = Flat(v.transform.position - at);
                if (d < best) { best = d; to = v.transform.position; }
            }
            return best < reach;
        }

        void Led(float dt)
        {
            bool finger = _grip != Grip.None;
            if (_bees != null) Fly(_bees, finger, dt * Session.Slow);
            float step = dt * Session.Slow;
            for (int i = _goats.Count - 1; i >= 0; i--) if (!Trot(_goats[i], finger, step)) _goats.RemoveAt(i);
        }

        void Fly(Cloud c, bool finger, float dt)
        {
            c.left -= dt;
            if (c.left <= 0) { _bees = null; return; }
            var to = c.at;
            if (finger) to = _goal; else if (Nearest(c.at, 40, c.met, out var who)) to = who;
            var way = to - c.at; way.y = 0;
            var want = Vector3.ClampMagnitude(way * 3f, finger ? 11f : 6f);
            c.v = Vector3.Lerp(c.v, want, 1 - Mathf.Exp(-dt * 5));
            c.at += c.v * dt;
            // over the roofs, where there are any
            c.at.y = Mathf.Lerp(c.at.y, Mathf.Max(TerrainBuilder.Floor(c.at.x, c.at.z) + 1.35f, View.Top(c.at) + 0.9f), 1 - Mathf.Exp(-dt * 6));
            float now = Time.unscaledTime;
            for (int i = 0; i < View.InSight.Count; i++)
            {
                var v = View.InSight[i];
                if (v.Down || (c.met.TryGetValue(v.citizenId, out float when) && now < when) || Flat(v.transform.position - c.at) > 1.7f) continue;
                bool ok = Session.Handle(PlayerInput.Hand(HandStep.Person, c.hive.id, V(v.transform.position), V(c.v), v.citizenId)).ok;
                c.met[v.citizenId] = now + (ok ? 7f : 1f);
                if (ok) OnHit?.Invoke(c.hive, v.citizenId, c.met.Count);
            }
        }

        /// <returns>False once it is back in the pasture.</returns>
        bool Trot(Goat g, bool finger, float dt)
        {
            g.left -= dt; g.wait -= dt;
            if (g.left <= 0) g.home = true;
            float gallop = g.home ? 5.5f : finger ? 9.5f : 7.5f;
            // each has its own idea of where exactly
            float a = g.id * 1.7f + Time.unscaledTime * 0.7f;
            var to = g.at;
            if (g.home) { if (!Homeward(g, ref to, dt)) return false; }
            else if (finger) Round(g, ref to, _goal + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (0.5f + g.id * 0.35f));
            else if (Nearest(g.at, 45, _butted, out var who)) Round(g, ref to, who);
            var way = to - g.at; way.y = 0;
            var want = way.magnitude < 0.4f ? Vector3.zero : Vector3.ClampMagnitude(way * 4f, gallop);
            // not all on the same spot
            foreach (var o in _goats) if (o != g) { var d = g.at - o.at; d.y = 0; float m = d.magnitude; if (m < 1.1f) want += (m > 0.01f ? d / m : new Vector3(Mathf.Cos(g.id), 0, Mathf.Sin(g.id))) * (1.1f - m) * 7f; }
            g.v = Vector3.MoveTowards(g.v, want, 24f * dt);
            var on = _roller.Beside(g.at + g.v * dt, 0.45f);
            if (Roller.IsWater(on.x, on.z)) { g.v *= 0.2f; on = g.at; }       // goats don't swim
            float speed = dt > 1e-5f ? Flat(on - g.at) / dt : 0;
            if (speed > 0.4f) g.yaw = Mathf.MoveTowardsAngle(g.yaw, Mathf.Atan2(on.x - g.at.x, on.z - g.at.z) * Mathf.Rad2Deg, 620 * dt);
            g.phase += speed * dt / (Herd.Stride(Beast.Goat) * 2.3f) * Mathf.PI * 2;
            g.at = TerrainBuilder.Ground(on.x, on.z);
            if (speed > 5 && Random.value < dt * 5) View.Dust(g.at, 1);
            if (g.home || g.wait > 0) return true;
            float now = Time.unscaledTime;
            for (int i = 0; i < View.InSight.Count; i++)
            {
                var v = View.InSight[i];
                if (v.Down || (_butted.TryGetValue(v.citizenId, out float when) && now < when) || Flat(v.transform.position - g.at) > 1.25f) continue;
                bool ok = Session.Handle(PlayerInput.Hand(HandStep.Person, _gate.id, V(v.transform.position), V(g.v), v.citizenId)).ok;
                _butted[v.citizenId] = now + (ok ? 7f : 1f);
                if (!ok) continue;
                v.Knock(g.v.sqrMagnitude > 1 ? g.v : v.transform.position - g.at, 2.4f);
                Rig.Shake(0.3f, 0.16f);
                g.v *= 0.2f; g.wait = 0.5f;
                OnHit?.Invoke(_gate, v.citizenId, _butted.Count);
                break;
            }
            return true;
        }

        /// <summary>After the finger, or somebody, and round whatever house is in the way: not against its wall for ever.</summary>
        void Round(Goat g, ref Vector3 to, Vector3 aim)
        {
            to = aim;
            if (Time.unscaledTime >= g.looks)
            {
                g.looks = Time.unscaledTime + 0.2f + g.id * 0.013f;
                var way = _world.AvoidBuildings(new List<Vec2> { V(g.at), V(_roller.Beside(aim, 0.6f)) });
                g.corner = way.Count > 2 ? TerrainBuilder.Ground(way[1]) : (Vector3?)null;
            }
            if (!(g.corner is Vector3 corner)) return;
            var there = corner - g.at; there.y = 0;
            if (there.magnitude < 0.9f) { g.corner = null; g.looks = 0; }     // and what now?
            to = g.at + there.normalized * 3;
        }

        /// <summary>Back to the pasture, round the houses. A goat that has got itself stuck where nobody looks is simply home.</summary>
        /// <returns>False once it is there.</returns>
        bool Homeward(Goat g, ref Vector3 to, float dt)
        {
            if (Flat(_gateAt - g.at) < 1.5f) return false;
            if (g.way == null || g.stuck > 1.2f)
            {
                g.way = _world.AvoidBuildings(new List<Vec2> { V(g.at), V(_gateAt) });
                g.stuck = 0;
            }
            while (g.way.Count > 1 && Vec2.Distance(g.way[0], V(g.at)) < 1.2f) g.way.RemoveAt(0);
            to = TerrainBuilder.Ground(g.way[0]);
            g.stuck = Flat(g.v) < 1.2f ? g.stuck + dt : 0;
            if (g.left > -25) return true;
            var s = Rig.Cam.WorldToViewportPoint(g.at);
            return s.z > 0 && s.x > -0.05f && s.x < 1.05f && s.y > -0.05f && s.y < 1.05f;
        }

        // ------------------------------------------------------------------ pointing out what can be held

        float _nextGlint = 2; int _glint;

        /// <summary>Now and then something that can be taken hold of catches the light. What the player has had in the hand before no longer needs to.</summary>
        void Glint(float dt)
        {
            if (Busy || (_nextGlint -= dt) > 0) return;
            _nextGlint = 1.1f;
            var all = _world.Props;
            for (int n = 0; n < all.Count; n++)
            {
                var p = all[_glint++ % all.Count];
                if (!p.active || (Kinds & (1 << (int)p.type)) != 0 || !_world.CanLift(p)) continue;
                var at = TerrainBuilder.Ground(p.type == PropType.Cart ? _world.CartPosition(Session.DisplayTime) : p.pos) + Vector3.up * (World.IsToy(p.type) ? ToyView.Lift(p.type) : p.type == PropType.Lantern ? 2.4f : 0.5f);
                var s = Rig.Cam.WorldToViewportPoint(at);
                if (s.z < 0 || s.x < 0.03f || s.x > 0.97f || s.y < 0.12f || s.y > 0.95f) continue;
                View.Glint(at, World.IsToy(p.type) ? 1.1f : 0.5f);
                return;
            }
        }

        // ------------------------------------------------------------------ drawing

        Transform _ring; Material _ringMat; float _ringShown;

        void Awake()
        {
            var go = new GameObject("HandRing") { layer = Fx.Signs };
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = Fx.Ring(0.86f, 1f, 48);
            var mr = go.AddComponent<MeshRenderer>();
            _ringMat = Mats.NewGlow(new Color(1.5f, 1.2f, 0.6f), 0, 8);
            mr.sharedMaterial = _ringMat; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _ring = go.transform; go.SetActive(false);
            var far = new GameObject("CallRing") { layer = Fx.Signs };
            far.transform.SetParent(transform, false);
            far.AddComponent<MeshFilter>().sharedMesh = Fx.Ring(0.955f, 1f, 72);
            var fr = far.AddComponent<MeshRenderer>();
            _farMat = Mats.NewGlow(Color.white, 1.5f, 18);
            fr.sharedMaterial = _farMat; fr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _farRing = far.transform; far.SetActive(false);
        }

        /// <summary>Everything loose that has no picture of its own in the village. Called while the animals are being drawn.</summary>
        public void Draw(Herd herd, Mayhem mayhem, float dt)
        {
            foreach (var l in _loose)
            {
                var b = l.body;
                if (b.under > 0) continue;
                switch (b.Kind)
                {
                    case LooseKind.Barrel: herd.Thing(Beast.Barrel, b.at, b.turn * Quaternion.Euler(b.spin, 0, 0), 1f, Color.white); break;
                    case LooseKind.Melon: herd.Thing(Beast.Melon, b.at, b.turn, 1.15f, Color.white); break;
                    default:
                        if (!l.go) break;
                        // what is flat lies on the ground, and not half its height above it
                        var lies = b.Kind == LooseKind.Cloth || b.Kind == LooseKind.Sign ? Vector3.up * (Mathf.Abs((b.turn * Vector3.forward).y) * (b.Make.radius - 0.07f)) : Vector3.zero;
                        l.go.transform.SetPositionAndRotation(b.at - lies - b.turn * l.middle, b.turn);
                        break;
                }
                if (l.broken) continue;
                // where it hangs in the air shows best by its shadow
                float floor = TerrainBuilder.Floor(b.at.x, b.at.z), high = Mathf.Max(0, b.at.y - floor - b.Make.radius);
                if (b.Kind != LooseKind.Cart && (b.Kind != LooseKind.Pebble || high > 0.2f))
                    CitizenView.Sprites?.Shadow(new Vector3(b.at.x, floor, b.at.z), Mathf.Max(0.42f, b.Make.radius * 1.35f) * (1 + high * 0.05f), 0.5f / (1 + high * 0.12f));
            }
            if (_bees != null) Mayhem.Swarm(_bees.at, 16, 1.25f + 0.2f * Mathf.Sin(Time.unscaledTime * 5), 0.38f, Mathf.Clamp01(_bees.left));
            mayhem.GoatsLed = _goats.Count;
            bool called = _grip == Grip.Called;
            mayhem.Called = called && _act >= 0 ? (_act, _goal) : ((int, Vector3)?)null;
            mayhem.Hanging = called && _called == PowerType.ShootingStar ? _goal : (Vector3?)null;
            foreach (var g in _goats)
                herd.Walk(Beast.Goat, g.at, g.yaw, g.phase, Mathf.Clamp01(Flat(g.v) / 7f), 0, Time.time * 3f + g.id, 1.12f, Herd.Coat(Beast.Goat, g.id));
            Ring(dt);
            FarRing(dt);
        }

        /// <summary>A ring on the ground: here it will come down if it is let go now, and here is where the bees are being led.</summary>
        void Ring(float dt)
        {
            bool show = (_grip == Grip.Hold && _held != null && _held.body.Make.carry > 0 && _over == float.MinValue) || _grip == Grip.Lead;
            _ringShown = Mathf.MoveTowards(_ringShown, show ? 1 : 0, dt * 7);
            if (_ring.gameObject.activeSelf != _ringShown > 0) _ring.gameObject.SetActive(_ringShown > 0);
            if (_ringShown <= 0) return;
            var at = _grip == Grip.Lead || _held == null ? _goal : _held.body.at;
            if (show) _ring.position = TerrainBuilder.Ground(at.x, at.z) + Vector3.up * 0.12f;
            float r = (_grip == Grip.Lead ? 1.6f : 0.95f) * (1 + Mathf.Sin(Time.unscaledTime * 7f) * 0.05f) * _ringShown;
            _ring.localScale = new Vector3(r, 1, r);
        }
    }
}
