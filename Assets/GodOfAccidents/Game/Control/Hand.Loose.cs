using System.Collections.Generic;
using GOA.Sim;
using UnityEngine;

namespace GOA.Game
{
    /// <summary>What has left the hand, or is still in it: how it is aimed, whom it hits, and what becomes of it where it lands.</summary>
    public sealed partial class Hand
    {
        /// <summary>From this speed on (metres a second) it is more than a touch.</summary>
        const float Hurts = 3f;

        sealed class Loose
        {
            public Prop prop; public int piece;
            public Body body;
            public GameObject go;                 // the pieces of a toy that are drawn one by one
            public Vector3 middle;
            public Vector3 from;                  // where it was taken up, or was sent off by something else
            public float age, dusty;
            public int hits;                      // how many people this throw has met
            public bool broken, landed;
            public bool clear;                    // it has been away from the stack that it was taken from
            public readonly Dictionary<int, float> met = new Dictionary<int, float>();   // whom not to ask about again before when

            public void Fresh() { hits = 0; age = 0; landed = clear = false; met.Clear(); from = body.at; }
            public bool Toy => World.IsToy(prop.type);
        }

        readonly List<Loose> _loose = new List<Loose>();
        float _stop;      // a blow holds everything up for a moment, or it would be over before it was seen

        bool Moving { get { foreach (var l in _loose) if (!l.body.still) return true; return false; } }

        /// <summary>The pebble, trinket, lantern or cart with this number, while it is loose.</summary>
        Loose At(int prop) { foreach (var l in _loose) if (l.prop.id == prop && !l.Toy) return l; return null; }
        public Body BodyOf(int prop) => _shoved != null && _shoved.id == prop ? _shove : At(prop)?.body;

        /// <summary>What is written beside the thing that was thrown last ("38 m"), and where.</summary>
        public string Caption { get; private set; } = "";
        public Vector3 CaptionAt { get; private set; }
        public bool CaptionBest { get; private set; }
        /// <summary>It only says what the finger is doing: no need to shout.</summary>
        public bool CaptionSmall { get; private set; }
        float _captionUntil;

        static Vec2 V(Vector3 v) => new Vec2(v.x, v.z);

        (Vector3 at, Quaternion turn) PlaceOf(Prop p, int piece)
        {
            if (World.IsToy(p.type)) return View.Toy(p.id).Place(piece);
            var seen = View.Single(p.id);
            var turn = seen ? seen.rotation : Quaternion.identity;
            var kind = Make.KindOf(p.type);
            if (kind == LooseKind.Lantern) return (TerrainBuilder.Ground(p.pos) + Vector3.up * 2.35f, turn);
            return (TerrainBuilder.Ground(kind == LooseKind.Cart ? _world.CartPosition(Session.DisplayTime) : p.pos) + Vector3.up * Make.Of(kind).radius, turn);
        }

        /// <summary>It is loose from here on.</summary>
        Loose Let(Prop p, int piece, Vector3 at, Quaternion turn)
        {
            var kind = Make.KindOf(p.type);
            var l = new Loose { prop = p, piece = piece, body = new Body(kind, at) { turn = turn } };
            if (l.Toy) View.Toy(p.id)?.Take(piece);
            if (kind == LooseKind.Cloth || kind == LooseKind.Hive || kind == LooseKind.Sign)
            {
                var (mesh, mat, middle) = ToyView.Piece(kind, piece);
                l.middle = middle;
                l.go = new GameObject("Loose_" + kind);
                l.go.transform.SetParent(transform, false);
                l.go.AddComponent<MeshFilter>().sharedMesh = mesh;
                l.go.AddComponent<MeshRenderer>().sharedMaterial = mat;
                l.go.transform.SetPositionAndRotation(at - turn * middle, turn);
            }
            _loose.Add(l);
            return l;
        }

        /// <summary>Something else has brought the whole stack down, and its pieces lie about.</summary>
        static bool Down(Prop p) => World.IsToy(p.type) && p.state > 0 && p.state <= World.ByHand && World.Pieces(p.type) > 1;

        /// <summary>One of them is taken up. From here on the others are as loose as that one.</summary>
        Loose Scattered(Prop p, List<Fallen> lying, int piece)
        {
            Loose taken = null;
            foreach (var f in lying)
            {
                var l = Let(p, f.piece, f.at, f.turn);
                l.body.spin = f.spin; l.body.still = true;
                if (f.piece == piece) taken = l;
            }
            return taken;
        }

        void Remove(Loose l)
        {
            if (l.go) Destroy(l.go);
            _loose.Remove(l);
            if (_held == l) { _held = null; if (_grip == Grip.Hold) _grip = Grip.None; }
        }

        // ------------------------------------------------------------------ a little help

        /// <summary>
        /// The picture is flat, and the ground under a finger lies a good way behind whatever stands there. But a finger on
        /// somebody means them, and one on a stack of barrels means the barrels: what is in the hand goes to their feet, and
        /// not past them and out of sight.
        /// </summary>
        /// <param name="pos">Where the thing is held, a little above the finger.</param>
        bool Meant(Vector2 pos, Vector2 finger, out Vector3 foot)
        {
            var l = _held; var cam = Rig.Cam;
            foot = default;
            if (l == null) return false;
            float scale = Frame.Height / (2 * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad)), least = Powers.Reach(7), best = float.MaxValue;
            var to = foot;
            // how far from its middle line, in its own widths: up to one, the finger is on it
            void Offer(Vector2 from, Vector3 at, float low, float high, float wide, float behind)
            {
                Vector3 a = cam.WorldToScreenPoint(at + Vector3.up * low), b = cam.WorldToScreenPoint(at + Vector3.up * high);
                if (a.z < 0.5f || b.z < 0.5f) return;
                Vector2 p = a, way = (Vector2)b - p;
                float k = Mathf.Clamp01(Vector2.Dot(from - p, way) / Mathf.Max(1e-3f, way.sqrMagnitude));
                float off = Vector2.Distance(from, p + way * k) / (wide * scale / a.z + least);
                if (off > 1 || off + behind >= best) return;
                best = off + behind; to = at;
            }
            float now = Time.unscaledTime;
            foreach (var v in View.InSight)
                if (!v.Down && !(l.met.TryGetValue(v.citizenId, out float again) && now < again)) Offer(pos, v.transform.position, 0.3f, 1.6f * v.transform.localScale.y, 0.42f, 0);
            foreach (var p in _world.Props)
            {
                if (!CanRunInto(l, p)) continue;
                var at = Foot(p);
                float lift = ToyView.Lift(p.type), wide = Knock(p.type) * 0.85f;
                Offer(pos, at, 0.4f, lift * 1.5f, wide, 1);
                if (Powers.ByTouch && l.body.Make.carry <= 0) Offer(finger, at, 0.4f, lift * 1.5f, wide, 2);
            }
            foot = to;
            return best < float.MaxValue;
        }

        Vector3 Foot(Prop p) => TerrainBuilder.Ground(p.type == PropType.Cart ? _world.CartPosition(Session.DisplayTime) : p.pos);

        /// <summary>Whether something would come of it if this ran into that. (What rolls passes under the lantern; what has only just been pulled off a stack is still in it.)</summary>
        bool CanRunInto(Loose l, Prop p) =>
            p == l.prop ? l.clear && Leftover(p) : Leftover(p) || (_world.CanKnock(p) && (p.type != PropType.Lantern || l.body.Make.carry > 0));

        /// <summary>
        /// A finger is not a rifle. A throw that would only just miss somebody is turned towards them, a little way, and one
        /// through the air comes down where they will be. A stack of barrels is as good as somebody, if nobody is nearer to
        /// where it goes. The very first push of all finds the barrels even when it is a clumsy one.
        /// </summary>
        void Aim(Loose l)
        {
            var b = l.body;
            float speed = b.Speed;
            bool first = Session.FirstPush;
            if (speed < (first ? 1f : 4.5f)) return;
            var dir = new Vector3(b.v.x, 0, b.v.z) / speed;
            bool air = b.Make.carry > 0;
            float range = air ? Reaches(b, speed) : 34, wide = air ? 14 : 9, best = 1;
            Vector3 to = default; bool any = false;
            foreach (var v in View.InSight)
            {
                if (v.Down) continue;
                var at = v.transform.position;
                float far = Flat(at - b.at);
                at += v.Going * (far / speed);
                far = Flat(at - b.at);
                if (far < 1 || far > range * 1.35f + 1.5f) continue;
                float off = Vector3.Angle(dir, new Vector3(at.x - b.at.x, 0, at.z - b.at.z));
                float cost = off / wide * 0.7f + (air ? Mathf.Abs(far - range) / (range * 0.42f + 2) * 0.5f : far / 90);
                if (off > wide || cost >= best) continue;
                best = cost; to = at; any = true;
            }
            foreach (var p in _world.Props)
            {
                if (!CanRunInto(l, p)) continue;
                bool meant = first && p.id == Session.FirstPrank;
                var at = Foot(p);
                float far = Flat(at - b.at), cone = meant ? 48 : wide;
                if (far < 1 || (far > range * 1.35f + 1.5f && !meant)) continue;
                float off = Mathf.Max(0, Vector3.Angle(dir, new Vector3(at.x - b.at.x, 0, at.z - b.at.z)) - Mathf.Asin(Mathf.Clamp01(Knock(p.type) / far)) * Mathf.Rad2Deg);
                float cost = 0.25f + off / cone * 0.6f + (air ? Mathf.Abs(far - range) / (range * 0.42f + 2) * 0.5f : far / 90);
                if (off > cone || cost >= best) continue;
                best = cost; to = at; any = true;
                if (meant) speed = Mathf.Max(speed, Mathf.Sqrt(11 * far) + 1.5f);   // and it gets there
            }
            if (!any) return;
            var want = new Vector3(to.x - b.at.x, 0, to.z - b.at.z);
            float way = want.magnitude; want /= way;
            dir = Vector3.Slerp(dir, want, first ? 1 : 0.85f);
            if (air)
                for (int i = 0; i < 7; i++) speed = Mathf.Clamp(speed * Mathf.Clamp(way / Mathf.Max(0.5f, Reaches(b, speed)), 0.6f, 1.6f), 2f, b.Make.top * 1.15f);
            float up = air ? speed * b.Make.loft + 1.2f : b.v.y;
            b.v = new Vector3(dir.x * speed, up, dir.z * speed);
        }

        /// <summary>How far it would fly before it is down among the heads.</summary>
        static float Reaches(Body b, float speed)
        {
            float y = b.at.y - TerrainBuilder.Floor(b.at.x, b.at.z) - 1.2f, up = speed * b.Make.loft + 1.2f, d = 0, v = speed;
            for (int i = 0; i < 240 && y > 0; i++)
            {
                const float h = 1 / 60f;
                up = Mathf.Max(up - Roller.Gravity * h, -b.Make.sink);
                v *= Mathf.Exp(-b.Make.air * h); y += up * h; d += v * h;
            }
            return d;
        }

        /// <summary>What rolls bends towards legs, as pebbles do.</summary>
        void Bend(Loose l, float dt)
        {
            var b = l.body;
            float speed = b.Speed;
            if (b.held || b.flying || speed < 4 || b.Make.carry > 0) return;
            var dir = new Vector3(b.v.x, 0, b.v.z) / speed;
            float best = 4.5f; Vector3 to = default;
            foreach (var v in View.InSight)
            {
                if (v.Down || (l.met.TryGetValue(v.citizenId, out float when) && Time.unscaledTime < when)) continue;
                var d = v.transform.position - b.at; d.y = 0;
                float far = d.magnitude;
                if (far < best && far > 0.4f && Vector3.Dot(d / far, dir) > 0.8f) { best = far; to = d / far; }
            }
            if (best >= 4.5f) return;
            dir = Vector3.RotateTowards(dir, to, 95 * Mathf.Deg2Rad * dt, 0);
            b.v.x = dir.x * speed; b.v.z = dir.z * speed;
        }

        // ------------------------------------------------------------------ on its way

        void Move(float dt)
        {
            if (_held != null) { _held.body.goal = _goal; _held.body.over = _over; }
            float free = dt * Session.Slow;
            if (_stop > 0) { _stop -= dt; free *= 0.06f; }
            Body loudest = null;
            for (int i = _loose.Count - 1; i >= 0; i--)
            {
                if (i >= _loose.Count) continue;
                var l = _loose[i]; var b = l.body;
                if (l.Toy && !World.IsInHand(l.prop)) { PutBack(l); continue; }
                if (b.still) continue;
                var from = b.at;
                Bend(l, free);
                l.age += dt;
                var met = _roller.Tick(b, b.held ? dt : free);
                if (b.under <= 0 && !l.broken) { People(l, from, dt); if (!_loose.Contains(l)) continue; Toys(l, from); if (!_loose.Contains(l)) continue; }
                Lands(l, met);
                if (!_loose.Contains(l)) continue;
                Trails(l, from);
                if (!b.flying && b.under <= 0 && b.Make.carry <= 0 && (loudest == null || b.Speed > loudest.Speed)) loudest = b;
            }
            Clash();
            if (Audio) Audio.Roll(loudest != null ? loudest.Speed : 0, loudest != null ? loudest.at : Vector3.zero, loudest?.Kind ?? LooseKind.Pebble);
            if (_captionUntil > 0 && Time.unscaledTime > _captionUntil) { Caption = ""; _captionUntil = 0; }
        }

        /// <summary>
        /// Somebody has put the stack right again. What lies about goes back to it; what is still in the hand or in the air
        /// becomes the first piece that is missing from the new one.
        /// </summary>
        void PutBack(Loose l)
        {
            if ((l.body.held || !l.body.still) && !l.broken && _world.CanLift(l.prop) && Session.Handle(PlayerInput.Hand(HandStep.Lift, l.prop.id, l.prop.pos)).ok)
            {
                var toy = View.Toy(l.prop.id);
                if (toy != null) { l.piece = l.body.Kind == LooseKind.Cloth ? l.piece : toy.Next(l.piece); toy.Take(l.piece); }
                l.met.Clear();
                return;
            }
            View.Dust(l.body.at, 6);
            Remove(l);
        }

        static float Flat(Vector3 v) => Mathf.Sqrt(v.x * v.x + v.z * v.z);

        /// <summary>How close the way from a to b comes to p, seen from above.</summary>
        static float Near(Vector3 a, Vector3 b, Vector3 p)
        {
            float x = b.x - a.x, z = b.z - a.z, l2 = x * x + z * z;
            float k = l2 < 1e-6f ? 0 : Mathf.Clamp01(((p.x - a.x) * x + (p.z - a.z) * z) / l2);
            return Flat(new Vector3(a.x + x * k - p.x, 0, a.z + z * k - p.z));
        }

        void People(Loose l, Vector3 from, float dt)
        {
            var b = l.body;
            if (b.held && b.Make.carry > 0) return;       // it passes over their heads
            float speed = b.flying ? b.v.magnitude : b.Speed;
            float now = Time.unscaledTime;
            if (speed < (b.Kind == LooseKind.Cloth ? 0.4f : 1.5f)) return;
            for (int i = 0; i < View.InSight.Count; i++)
            {
                var v = View.InSight[i];
                if (v.Down || (l.met.TryGetValue(v.citizenId, out float again) && now < again)) continue;
                var at = v.transform.position; float size = v.transform.localScale.y;
                float high = b.at.y - at.y;
                if (high > 1.9f * size + b.Make.radius || high < -1.5f) continue;
                float near = Near(from, b.at, at);
                if (near > b.Make.reach + (size - 1) * 0.25f)
                {
                    // it only just missed them, and they know it
                    if (near < 2.1f && speed > 7 && !v.Acting && v.Quiet) { v.LookAt(b.at + b.v * 0.6f, 1.6f); v.Feel(Feeling.Shout, 1.3f); }
                    continue;
                }
                if (b.Kind != LooseKind.Cloth && speed < Hurts) continue;
                Hit(l, v, speed);
                if (!_loose.Contains(l)) return;
            }
        }

        void Hit(Loose l, CitizenView v, float speed)
        {
            var b = l.body; var at = v.transform.position; float now = Time.unscaledTime;
            View.SheetFrom = b.at;
            var r = Session.Handle(PlayerInput.Hand(HandStep.Person, l.prop.id, V(at), V(b.v), v.citizenId));
            View.SheetFrom = null;
            l.met[v.citizenId] = now + (r.ok ? 6f : 0.8f);
            if (!r.ok) return;
            l.hits++;
            var way = Flat(b.v) > 1.5f ? b.v : at - b.at;
            v.Knock(way, Mathf.Lerp(0.7f, b.Kind == LooseKind.Cart || b.Kind == LooseKind.Barrel ? 4f : 3f, Mathf.InverseLerp(3, 22, speed)));
            Rig.Shake(Mathf.Lerp(0.15f, 0.5f, speed / 22), 0.16f);
            _stop = 0.055f;
            float keeps = 1 - b.Make.loses;
            if (!b.held) { b.v.x *= keeps; b.v.z *= keeps; }
            OnHit?.Invoke(l.prop, v.citizenId, l.hits);
            switch (b.Kind)
            {
                case LooseKind.Melon: case LooseKind.Lantern: Break(l); break;
                case LooseKind.Hive: Break(l); break;
                case LooseKind.Cloth: Remove(l); break;       // it is on their head now
                case LooseKind.Sign: case LooseKind.Trinket:
                    // off their head it goes, up and a little back
                    b.v = new Vector3(-b.v.x * 0.25f, 3.2f, -b.v.z * 0.25f); b.flying = true;
                    break;
                case LooseKind.Pebble:
                    if (speed > 9 && !b.held) { b.v.y = 2.4f; b.flying = true; }
                    break;
            }
        }

        /// <summary>How near something has to come to set this off.</summary>
        static float Knock(PropType t) => t switch
        {
            PropType.Barrels => 1.5f, PropType.MelonStall => 1.6f, PropType.Laundry => 2.0f, PropType.Beehive => 0.85f, PropType.ShopSign => 1.9f, PropType.ChapelBell => 1.2f,
            PropType.GoatGate => 1.3f, PropType.Cart => 1.8f, _ => 0.8f,
        };

        void Toys(Loose l, Vector3 from)
        {
            var b = l.body;
            if (b.held && b.Make.carry > 0) return;
            float speed = b.flying ? b.v.magnitude : b.Speed;
            if (speed < (Session.FirstPush ? 0.7f : Hurts) || b.Kind == LooseKind.Cloth) return;     // (the very first push may be a timid one)
            foreach (var p in _world.Props)
            {
                bool left = Leftover(p);
                if (!left && (p == l.prop || !_world.CanKnock(p))) continue;
                var at = Foot(p);
                float gap = Near(from, b.at, at) - Knock(p.type) - b.Make.radius;
                if (p == l.prop && !l.clear) { l.clear = gap > 0.7f; continue; }      // (it is only just being pulled off)
                if (gap > 0) continue;
                float high = b.at.y - at.y;
                if (p.type == PropType.Lantern ? high < 1.5f || high > 3.2f : high > 3.4f) continue;
                if (left) Topple(p, b.at, b.v);
                else if (!Session.Handle(PlayerInput.Hand(HandStep.Thing, l.prop.id, V(b.at), V(b.v), p.id)).ok) continue;
                View.Toy(p.id)?.Touch();
                if (Audio) Audio.At("bonk", at, 0.8f, 0.1f);
                Rig.Shake(0.4f, 0.2f);
                _stop = 0.07f;
                OnHit?.Invoke(l.prop, -1, l.hits);
                if (b.Make.breaks) { Break(l); return; }
                if (!b.held) { b.v.x *= -0.22f; b.v.z *= -0.22f; }
                return;
            }
        }

        /// <summary>What is left of a stack that the player has been taking from.</summary>
        static bool Leftover(Prop p) => (p.type == PropType.Barrels || p.type == PropType.MelonStall) && p.state > World.ByHand && World.Taken(p) < World.Pieces(p.type);

        /// <summary>
        /// A whole stack gives way in the village's own fashion (World.Pranks.cs). What is left of one simply tumbles, each
        /// piece for itself, away from whatever ran into it: from then on they are as loose as the one that was taken first.
        /// </summary>
        void Topple(Prop p, Vector3 from, Vector3 v, int by = -1)
        {
            var toy = View.Toy(p.id);
            if (toy == null) return;
            float push = Mathf.Min(Flat(v), 14f);
            for (int i = World.Pieces(p.type) - 1, n = 0; i >= 0 && n < 6; i--)
            {
                if (!toy.Has(i)) continue;
                var (at, turn) = toy.Place(i);
                if (!Session.Handle(PlayerInput.Hand(HandStep.Lift, p.id, p.pos, default, by)).ok) return;
                var b = Let(p, i, at, turn).body;
                var away = new Vector3(at.x - from.x + Random.Range(-0.5f, 0.5f), 0, at.z - from.z + Random.Range(-0.5f, 0.5f)).normalized;
                b.v = new Vector3(v.x, 0, v.z).normalized * push * Random.Range(0.35f, 0.7f) + away * Random.Range(2.5f, 5f) + Vector3.up * Random.Range(1.5f, 3.5f);
                b.flying = true;
                n++;
            }
        }

        // ------------------------------------------------------------------ one against the other

        readonly List<Loose> _cracked = new List<Loose>();

        static bool Solid(Loose l) => !l.broken && l.body.under <= 0 && l.body.Kind != LooseKind.Cloth && !(l.body.held && l.body.Make.carry > 0);

        /// <summary>Loose things knock into each other, and into whatever was only lying in their way.</summary>
        void Clash()
        {
            for (int i = _loose.Count - 1; i >= 0; i--)
            {
                var l = _loose[i]; var b = l.body;
                if (b.still || !Solid(l) || (b.flying ? b.v.magnitude : b.Speed) < 1.5f) continue;
                foreach (var p in _world.Props)
                {
                    // a pebble that lies there is the village's until something rolls into it
                    if (!p.active || (p.type != PropType.Pebble && p.type != PropType.GroundItem) || At(p.id) != null) continue;
                    float room = b.Make.radius + Make.Of(Make.KindOf(p.type)).radius;
                    if (Mathf.Abs(p.pos.x - b.at.x) > room || Mathf.Abs(p.pos.z - b.at.z) > room) continue;
                    var (at, turn) = PlaceOf(p, 0);
                    if ((at - b.at).sqrMagnitude > room * room || !Session.Handle(PlayerInput.Hand(HandStep.Lift, p.id, p.pos, default, ActBehind(l.prop))).ok) continue;
                    Let(p, 0, at, turn);
                }
            }
            for (int i = 0; i < _loose.Count; i++)
            {
                var a = _loose[i];
                if (!Solid(a)) continue;
                for (int j = i + 1; j < _loose.Count; j++)
                {
                    var c = _loose[j];
                    if ((a.body.still && c.body.still) || !Solid(c)) continue;
                    bool lay = a.body.still, lies = c.body.still;
                    float blow = Roller.Clash(a.body, c.body);
                    if (blow <= 0) continue;
                    if (lay) a.Fresh();
                    if (lies) c.Fresh();
                    if (blow > 1.5f && Audio) Audio.At(a.body.Kind == LooseKind.Pebble && c.body.Kind == LooseKind.Pebble ? "nudge" : "bonk", a.body.at, Mathf.InverseLerp(0.5f, 12, blow) * 0.8f, 0.15f);
                    if (blow < 4) continue;
                    View.Dust(a.body.at, 2);
                    if (a.body.Make.breaks && !a.body.held) _cracked.Add(a);
                    if (c.body.Make.breaks && !c.body.held) _cracked.Add(c);
                }
            }
            foreach (var l in _cracked) if (_loose.Contains(l) && !l.broken) Break(l);
            _cracked.Clear();
        }

        /// <summary>The act of the player that this thing is moving for (-1: nothing has come of it yet, so there is none).</summary>
        int ActBehind(Prop p)
        {
            var e = p.causeEventId >= 0 ? _world.Ledger.Get(p.causeEventId) : null;
            return e == null ? -1 : e.IsIntervention ? e.id : e.roots.Length > 0 ? e.roots[0] : -1;
        }

        // ------------------------------------------------------------------ what becomes of it

        void Lands(Loose l, Met met)
        {
            var b = l.body; var at = b.at;
            if ((met & Met.Skip) != 0)
            {
                View.Splash(new Vector3(at.x, TerrainBuilder.RiverSurface(at.z), at.z), 16);
                if (Audio) Audio.At("plop", at, 0.5f, 0.15f);
                Say($"{b.skips} {(b.skips == 1 ? "skip" : "skips")}", at, b.skips > 1 && Records.Skips(b.skips));
            }
            if ((met & Met.Water) != 0)
            {
                var top = new Vector3(at.x, TerrainBuilder.RiverSurface(at.z), at.z);
                View.Splash(top, b.Kind == LooseKind.Cart ? 130 : 46);
                if (Audio) Audio.At("plop", at, 1, 0.06f);
                Measured(l);
                // a pebble comes out on the bank in the end; a barrel floats off to the lake
                if (b.Kind == LooseKind.Hive || b.Kind == LooseKind.Lantern) { b.at = top; Break(l); }
                else if (l.Toy) Remove(l);
                return;
            }
            if ((met & (Met.Wall | Met.Tree)) != 0 && b.blow > 1.4f && !(b.held && b.blow < 6))
            {
                float loud = Mathf.InverseLerp(1, 16, b.blow);
                if (Audio) Audio.At(b.Kind == LooseKind.Pebble || b.Kind == LooseKind.Trinket ? "nudge" : b.Kind == LooseKind.Cloth ? "flutter" : "bonk", at, 0.35f + loud * 0.65f, 0.12f);
                if (b.blow > 5) View.Dust(at, 4);
                // (in the hand it takes more than a corner in the way, unless it is the well that it is rammed into)
                if (b.Kind == LooseKind.Cart && b.blow >= (!b.held || b.wall >= 0 && _world.Buildings[b.wall].type == BuildingType.Well ? World.CrashSpeed : 13f)) { Wreck(l); return; }
                if (b.Make.breaks && !b.held) { Break(l); return; }
                if (b.held) b.blow = 0;
            }
            if ((met & Met.Roof) != 0)
            {
                if (b.Make.breaks) { Break(l); return; }
                if (!l.landed) { l.landed = true; if (Audio) Audio.At(b.Kind == LooseKind.Cloth ? "flutter" : "nudge", at, 0.7f, 0.1f); }
            }
            if ((met & Met.Ground) != 0 && b.blow > 1.2f && !b.held)
            {
                if (b.Make.breaks) { Break(l); return; }
                if (Audio) Audio.At(b.Kind == LooseKind.Cloth ? "flutter" : b.Kind == LooseKind.Pebble || b.Kind == LooseKind.Trinket ? "nudge" : "thud", at, Mathf.InverseLerp(0.5f, 9, b.blow) * 0.7f, 0.1f);
                if (b.blow > 3) View.Dust(TerrainBuilder.Ground(at.x, at.z), 5);
            }
            if ((met & Met.Still) != 0) Rests(l, (met & Met.Ashore) != 0);
            else if (!b.flying) Running(l);
        }

        /// <summary>It lies still. What belongs to a toy stays lying there until somebody clears it away; the rest is the village's again.</summary>
        void Rests(Loose l, bool ashore)
        {
            if (!ashore) Measured(l);
            if (l.Toy) return;
            Session.Handle(PlayerInput.Hand(HandStep.Rest, l.prop.id, V(l.body.at)));
            Remove(l);
        }

        void Wreck(Loose l)
        {
            var at = l.body.at;
            View.Dust(at, 30);
            DebrisFx.Spawn(at + Vector3.up * 0.6f, Palette.Wheat, 14, 5f); DebrisFx.Spawn(at + Vector3.up * 0.4f, Palette.Timber, 8, 5f);
            if (Audio) Audio.At("crash", at, 1);
            Rig.Shake(0.9f, 0.35f);
            Session.Handle(PlayerInput.Hand(HandStep.Rest, l.prop.id, V(at), V(l.body.face * l.body.blow)));
            Measured(l);
            Remove(l);
        }

        /// <summary>A melon bursts, a hive opens, a lantern spills.</summary>
        void Break(Loose l)
        {
            var b = l.body; var at = b.at; var ground = TerrainBuilder.Ground(at.x, at.z);
            Session.Handle(PlayerInput.Hand(HandStep.Rest, l.prop.id, V(at), V(b.v)));
            Measured(l);
            switch (b.Kind)
            {
                case LooseKind.Melon:
                    View.BurstMelon(at);
                    if (Audio) Audio.At("splat", at, 1, 0.12f);
                    Remove(l);
                    break;
                case LooseKind.Hive:
                    DebrisFx.Spawn(at, new Color(0.90f, 0.70f, 0.34f), 12, 4f);
                    View.Dust(ground, 10);
                    if (Audio) { Audio.At("crash", at, 0.5f, 0.1f); Audio.At("buzz", at, 1); }
                    b.at = ground + Vector3.up * 0.3f; b.v = Vector3.zero; b.turn = Quaternion.Euler(0, b.yaw, 0) * Quaternion.Euler(104, 0, 0); b.still = true; b.held = false;
                    l.broken = true;
                    if (_held == l) { _held = null; _grip = Grip.None; }
                    SendBees(l.prop, ground);
                    break;
                default:
                    DebrisFx.Spawn(at, Palette.Iron, 6, 4f); DebrisFx.Spawn(at, Palette.WindowGlow, 5, 3.5f);
                    if (Audio) Audio.At("crash", at, 0.8f, 0.1f);
                    Remove(l);
                    break;
            }
        }

        // ------------------------------------------------------------------ how far

        void Say(string what, Vector3 at, bool best, float secs = 1.6f)
        {
            Caption = what; CaptionAt = at + Vector3.up * 1.6f; CaptionBest = best; CaptionSmall = false; _captionUntil = Time.unscaledTime + secs;
        }

        /// <summary>
        /// How far it has come. What is thrown: from the hand on. What is rolled: from where it was taken up, straight across
        /// the village, because pushing it all that way is the same feat as giving it one big flick.
        /// </summary>
        static float Way(Loose l) => l.body.Make.carry > 0 ? l.body.gone : Flat(l.body.at - l.from);

        /// <summary>While it rolls, the metres count up beside it; in the hand, too, once it is a long way.</summary>
        void Running(Loose l)
        {
            var b = l.body; float way = Way(l);
            if (b.held ? b.Make.carry > 0 || way < 18 : l != _watch || way < 9) return;
            Say($"{Mathf.FloorToInt(way)} m", b.at, false);
        }

        void Measured(Loose l)
        {
            var b = l.body; float way = Way(l);
            if (l.landed && b.Kind != LooseKind.Pebble || way < 12) return;
            bool best = Records.Far(b.Make.carry > 0, way);
            Say(best ? $"{Mathf.FloorToInt(way)} m  ·  your best!" : $"{Mathf.FloorToInt(way)} m", b.at, best, best ? 2.8f : 1.8f);
            if (best && Audio) Audio.Ui("charged");
            b.gone = 0; l.from = b.at;
        }

        /// <summary>A puff of dust for every metre or so of road.</summary>
        void Trails(Loose l, Vector3 from)
        {
            var b = l.body;
            if (b.under > 0) return;
            float speed = b.Speed;
            if (speed > 4) View.Startle(b.at, b.Kind == LooseKind.Pebble ? 3f : 5f);
            if (b.flying || b.Make.carry > 0 || speed < 5) return;
            l.dusty += Flat(b.at - from);
            float every = b.Kind == LooseKind.Cart ? 0.8f : 1.5f;
            if (l.dusty < every) return;
            l.dusty = 0;
            if (Roller.IsWater(b.at.x, b.at.z)) View.Splash(new Vector3(b.at.x, TerrainBuilder.RiverSurface(b.at.z), b.at.z), 4);
            else View.Dust(TerrainBuilder.Ground(b.at.x, b.at.z), b.Kind == LooseKind.Pebble ? 1 : 2);
        }

        // ------------------------------------------------------------------ leaving

        /// <summary>
        /// The village is about to be put away, or a page opens over it: let go, and let everything that still moves come to
        /// rest, all in one moment, so that nothing is left in the air.
        /// </summary>
        public void Settle()
        {
            Drop();
            _bees = null; _goats.Clear(); _watch = null; Caption = "";
            if (_roller == null || _world == null || Session.Timeline == null || Session.Timeline.World != _world || Session.Mode != SessionMode.Playing) { Forget(); return; }
            for (int i = _loose.Count - 1; i >= 0; i--)
            {
                if (i >= _loose.Count) continue;
                var l = _loose[i]; var b = l.body;
                if (l.broken && b.still) continue;      // (an empty hive lies where it lies)
                for (int k = 0; k < 200 && !b.still && !l.broken && _loose.Contains(l); k++)
                {
                    var met = _roller.Tick(b, 0.1f);
                    if ((met & (Met.Water | Met.Ground | Met.Wall | Met.Tree | Met.Roof)) != 0 && b.Make.breaks) { Session.Handle(PlayerInput.Hand(HandStep.Rest, l.prop.id, V(b.at))); l.broken = true; }
                }
                if (!l.Toy && !l.broken) Session.Handle(PlayerInput.Hand(HandStep.Rest, l.prop.id, V(b.still ? b.at : Roller.Ashore(b.at))));
                if (!l.Toy || l.body.Make.breaks) Remove(l);
            }
            _bees = null;
        }

        /// <summary>The wind takes along what the player could have pushed as well.</summary>
        public void Blow(Vec2 origin, Vec2 dir, int gust)
        {
            if (!On || _roller == null) return;
            foreach (var p in _world.Props)
            {
                if (!p.active || (p.type != PropType.Pebble && p.type != PropType.GroundItem) || At(p.id) != null) continue;
                var d = p.pos - origin;
                float along = d.x * dir.x + d.z * dir.z, aside = Mathf.Abs(d.x * dir.z - d.z * dir.x);
                if (along < -4 || along > 26 || aside > 6) continue;
                var (at, turn) = PlaceOf(p, 0);
                if (!Session.Handle(PlayerInput.Hand(HandStep.Lift, p.id, p.pos, default, gust)).ok) continue;
                Push(Let(p, 0, at, turn), dir, 13f);
            }
            foreach (var p in _world.Props)
            {
                if (!Leftover(p)) continue;
                var d = p.pos - origin;
                float along = d.x * dir.x + d.z * dir.z, aside = Mathf.Abs(d.x * dir.z - d.z * dir.x);
                if (along >= -4 && along <= 26 && aside <= 6) Topple(p, TerrainBuilder.Ground(p.pos) - new Vector3(dir.x, 0, dir.z) * 3, new Vector3(dir.x, 0, dir.z) * 13, gust);
            }
            foreach (var l in _loose)
            {
                var d = V(l.body.at) - origin;
                float along = d.x * dir.x + d.z * dir.z, aside = Mathf.Abs(d.x * dir.z - d.z * dir.x);
                if (!l.body.still || l.broken || along < -4 || along > 26 || aside > 6) continue;
                Push(l, dir, l.body.Kind == LooseKind.Cloth ? 12f : 8f);
            }
        }

        /// <summary>The ground gives a hop, and whatever is loose hops with it.</summary>
        void Jolt(Vector3 at, float reach, int act)
        {
            foreach (var p in _world.Props)
            {
                if (!p.active || Flat(TerrainBuilder.Ground(p.pos) - at) > reach) continue;
                if (Leftover(p)) { Topple(p, TerrainBuilder.Ground(p.pos) + Random.insideUnitSphere, Vector3.zero, act); continue; }
                if ((p.type != PropType.Pebble && p.type != PropType.GroundItem) || At(p.id) != null) continue;
                var (from, turn) = PlaceOf(p, 0);
                if (Session.Handle(PlayerInput.Hand(HandStep.Lift, p.id, p.pos, default, act)).ok) Hop(Let(p, 0, from, turn));
            }
            foreach (var l in _loose) if (l.body.still && !l.broken && Flat(l.body.at - at) < reach) Hop(l);
        }

        static void Hop(Loose l)
        {
            var way = Random.insideUnitCircle * 4f;
            l.Fresh();
            l.body.held = l.body.still = false; l.body.gone = 0;
            l.body.v = new Vector3(way.x, Random.Range(4f, 7f), way.y); l.body.flying = true;
        }

        void Push(Loose l, Vec2 dir, float speed)
        {
            var b = l.body; l.Fresh();
            b.held = b.still = false; b.gone = 0;
            b.v = new Vector3(dir.x * speed, b.Make.carry > 0 ? 5f : 1.5f, dir.z * speed); b.flying = true;
        }
    }

    /// <summary>The furthest a pebble has rolled, the furthest something has flown, and how often one has skipped on the water.</summary>
    public static class Records
    {
        public static bool Far(bool thrown, float metres)
        {
            var d = Profile.Data; int m = Mathf.FloorToInt(metres);
            if (m <= (thrown ? d.farThrow : d.farRoll)) return false;
            bool first = (thrown ? d.farThrow : d.farRoll) == 0;
            if (thrown) d.farThrow = m; else d.farRoll = m;
            Profile.Touch();
            return !first;       // the first one is always the best
        }

        public static bool Skips(int n)
        {
            if (n <= Profile.Data.skips) return false;
            Profile.Data.skips = n; Profile.Touch();
            return true;
        }
    }
}
