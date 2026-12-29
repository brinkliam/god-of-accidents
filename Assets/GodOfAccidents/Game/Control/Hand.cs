using System;
using System.Collections.Generic;
using GOA.Sim;
using UnityEngine;

namespace GOA.Game
{
    /// <summary>
    /// The player's own hand. Whatever is loose in the village can be taken hold of and does what such a thing would do:
    /// a pebble rolls along under the finger, a melon is carried about and dropped, a shop sign is thrown like a plate.
    /// What is fixed is pulled (the bell), swung open (the goat gate) or shoved (the hay cart). Letting go in the middle of a
    /// movement throws it.
    /// All of this happens in front of the player and in the player's time. The village only hears what comes of it: picked
    /// up, ran into somebody, came to rest (World.Hand.cs). How things move is Roller's business.
    /// This part has the finger in it; Hand.Loose.cs has what flies, and Hand.Led.cs what runs after the finger.
    /// </summary>
    public sealed partial class Hand : MonoBehaviour
    {
        public GameSession Session;
        public CameraRig Rig;
        public WorldView View;
        public PowerController Powers;
        public AudioDirector Audio;

        enum Grip { None, Touch, Hold, Rope, Gate, Lead, Light, Called }
        Grip _grip;
        Prop _prop; int _piece;      // what the finger is on
        Loose _held;
        Vector2 _from; float _since;
        Vector3 _goal;               // where on the village the finger points
        float _over;                 // and how high what it holds has to be there, over a house
        float _above;                // on a screen, things are held a little above the finger, or it would hide them
        bool _rung;
        float _gateFrom;
        readonly List<(float t, Vector3 at)> _trail = new List<(float, Vector3)>();   // where the finger has just been
        World _world;
        Roller _roller;

        /// <summary>
        /// Things can be taken hold of in every village except a challenge, where one may only nudge, and in a round against
        /// the clock.
        /// </summary>
        public bool On => Session != null && Session.AcceptsInput && Session.Round == null && Session.Timeline != null && Session.Timeline.World.Mischief;

        /// <summary>Something is in the hand, on its way, or running after the finger.</summary>
        public bool Busy => _grip != Grip.None || Moving || Following || _guest >= 0;
        float _busyAt = -99;
        /// <summary>For how many seconds the player's hands have been still, and everything they have thrown.</summary>
        public float Idle => Busy ? 0 : Time.unscaledTime - _busyAt;
        /// <summary>The finger has got hold of something.</summary>
        public bool Holding => _grip > Grip.Touch;
        /// <summary>What it is.</summary>
        public Prop Held => Holding && _grip < Grip.Lead ? _prop : null;

        /// <summary>Something has been taken hold of.</summary>
        public event Action<Prop> OnTaken;
        /// <summary>It has run into somebody: what, whom, and how many that makes with this throw.</summary>
        public event Action<Prop, int, int> OnHit;
        /// <summary>A finger tapped something that wants to be held.</summary>
        public event Action<Prop> OnTapped;

        // ------------------------------------------------------------------ the finger (called by PowerController)

        /// <summary>A finger comes down on the village, and no power is chosen: does the hand want it?</summary>
        public bool Press(Vector2 pos)
        {
            if (!On || _roller == null) return false;
            _from = pos; _since = Time.unscaledTime; _above = 0;
            if (Find(pos, out _prop, out _piece, out _held))
            {
                _grip = Grip.Touch;
                View.Toy(_prop.id)?.Touch();
                return true;
            }
            if (!Following) return false;
            _grip = Grip.Lead;       // whatever is loose with legs or wings comes after the finger
            return true;
        }

        /// <summary>The finger is lifted. True: it had only tapped, and nothing was taken.</summary>
        public bool LetGo()
        {
            var was = _grip;
            _grip = Grip.None;
            switch (was)
            {
                case Grip.Touch: _held = null; return true;
                case Grip.Hold: Throw(true); break;
                case Grip.Rope: case Grip.Gate: View.Toy(_prop.id)?.Hold(null); break;
                case Grip.Light: LightOut(); break;
                case Grip.Called: CallEnds(); break;
            }
            return false;
        }

        /// <summary>A second finger, or a page over the village: it slips out of the hand.</summary>
        public void Drop()
        {
            var was = _grip;
            _grip = Grip.None;
            if (was == Grip.Hold) Throw(false);
            else if (was == Grip.Rope || was == Grip.Gate) View.Toy(_prop.id)?.Hold(null);
            else if (was == Grip.Touch) _held = null;
            else if (was == Grip.Called && _act >= 0) CallEnds();
            _lit = _act = -1;
        }

        /// <summary>It was only a tap: the thing shivers, and says what it wants.</summary>
        public void Tapped()
        {
            if (_prop == null) return;
            View.Toy(_prop.id)?.Touch();
            if (!World.IsToy(_prop.type) && Audio) Audio.At("nudge", TerrainBuilder.Ground(_prop.pos), 0.5f, 0.1f);
            OnTapped?.Invoke(_prop);
        }

        /// <summary>How it is used, as it is right now: in its place, or lying about after something else has brought it down.</summary>
        public static string HintFor(Prop p) => !World.IsToy(p.type) || p.state <= 0 || p.state > World.ByHand ? HintFor(p.type) : p.type switch
        {
            PropType.Barrels => "They still roll. Hold one, and push it at somebody.",
            PropType.MelonStall => "Some of them are still whole. Hold one, and throw it.",
            PropType.ShopSign => "Hold the sign, and throw it like a plate.",
            _ => HintFor(p.type),
        };

        static string HintFor(PropType t) => t switch
        {
            PropType.Pebble => "Hold it and push: it rolls along with your finger. Let go with a flick, and it flies.",
            PropType.Barrels => "Hold a barrel and pull it off the stack. Then roll it at somebody.",
            PropType.MelonStall => "Hold a melon and drag it away. Let go with a flick to throw it.",
            PropType.Laundry => "Hold a sheet and pull it off the line. Let it go over somebody's head.",
            PropType.Beehive => "Hold the hive and carry it off. Where it lands, the bees come out.",
            PropType.ShopSign => "Hold the sign and pull it off. Then throw it like a plate.",
            PropType.GoatGate => "Hold the gate and swing it open. The goats run after your finger.",
            PropType.ChapelBell => "Hold the rope and swing it. Everybody comes to look.",
            PropType.Cart => "Hold the hay cart and push. It gets quite fast.",
            PropType.Lantern => "Hold the lantern and lift it off its hook.",
            _ => "Hold it and carry it somewhere. Let go over somebody's head.",
        };

        // ------------------------------------------------------------------ what is under the finger

        bool Find(Vector2 pos, out Prop prop, out int piece, out Loose again)
        {
            var w = _world; var cam = Rig.Cam;
            // from high up everything is small and close together, and a finger there mostly wants to move the village
            float best = Powers.Reach(Powers.ByTouch ? 60 : 40) * Mathf.Clamp(54f / Rig.Distance, 0.45f, 1.15f);
            Prop bp = null; int bi = 0; Loose bl = null;
            float scale = Frame.Height / (2 * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad));
            void Offer(Vector3 at, float size, Prop p, int i, Loose l)
            {
                var s = cam.WorldToScreenPoint(at);
                if (s.z < 0.5f) return;
                // anywhere on a large thing is as good as its middle
                float d = Mathf.Max(0, Vector2.Distance(pos, new Vector2(s.x, s.y)) - size * scale / s.z * 0.8f);
                d += Vector2.Distance(pos, new Vector2(s.x, s.y)) * 0.05f;
                if (d < best) { best = d; bp = p; bi = i; bl = l; }
            }
            foreach (var l in _loose) if (l.body.under <= 0 && !l.broken) Offer(l.body.at, l.body.Make.radius, l.prop, l.piece, l);
            foreach (var p in w.Props)
            {
                if (!p.active) continue;
                if (World.IsToy(p.type))
                {
                    var toy = View.Toy(p.id);
                    if (toy == null) continue;
                    if (p.type == PropType.ChapelBell)
                    {
                        Offer(TerrainBuilder.Ground(p.pos) + Vector3.up * 0.8f, 0.5f, p, 0, null); Offer(TerrainBuilder.Ground(p.pos) + Vector3.up * 2.1f, 0.6f, p, 0, null);
                        continue;
                    }
                    if (p.type == PropType.GoatGate) { Offer(toy.Place(0).at, 0.8f, p, 0, null); continue; }
                    if (!w.CanLift(p)) continue;
                    if (Down(p)) { foreach (var f in View.Lying(p)) Offer(f.at, 0.42f, p, f.piece, null); continue; }
                    for (int i = 0; i < World.Pieces(p.type); i++) if (toy.Has(i)) Offer(toy.Place(i).at, p.type == PropType.ShopSign || p.type == PropType.Laundry ? 0.6f : 0.42f, p, toy.Next(i), null);
                    continue;
                }
                if (!w.CanLift(p) || At(p.id) != null) continue;
                var g = TerrainBuilder.Ground(p.type == PropType.Cart ? w.CartPosition(Session.DisplayTime) : p.pos);
                Offer(g + Vector3.up * (p.type == PropType.Lantern ? 2.35f : p.type == PropType.Cart ? 1f : 0.3f), p.type == PropType.Cart ? 1.4f : 0.34f, p, 0, null);
            }
            prop = bp; piece = bi; again = bl;
            return bp != null;
        }

        // ------------------------------------------------------------------ every picture

        /// <summary>Called by the session before the village is drawn, so that what is in the hand is never a picture behind it.</summary>
        public void Tick(float dt)
        {
            var w = Session.InReplay || Session.Mode == SessionMode.Menu ? null : Session.Timeline?.World;
            if (w != _world) Meet(w);
            if (_roller == null) return;
            if (!On) { if (Busy || _loose.Count > 0) Settle(); return; }
            Point();
            switch (_grip)
            {
                case Grip.Touch:
                    if (Vector2.Distance(Powers.PointerAt, _from) > Powers.Reach(9) || Time.unscaledTime - _since > 0.14f) Take();
                    break;
                case Grip.Rope: Rope(); break;
                case Grip.Gate: Gate(); break;
                case Grip.Light: LeadOn(); break;
                case Grip.Called: CallOn(dt); break;
            }
            Introduce();
            Mote();
            if (Holding || Moving) Session.AtHand();
            if (Busy) _busyAt = Time.unscaledTime;
            Move(dt);
            Led(dt);
            Glint(dt);
            Watch(dt);
        }

        /// <summary>Another village, or another past of this one: nothing of what was loose is in it.</summary>
        void Meet(World w)
        {
            Forget();
            _world = w;
            _roller = w != null && w.Mischief ? new Roller(w, View.Top) { Trunk = p => View.Foliage.TrunkNear(p) } : null;
            if (_roller == null || !On) return;
            // the page was closed while something was still rolling: it has come to rest in the meantime
            foreach (var p in w.Props)
                if (p.active && World.IsInHand(p) && !World.IsToy(p.type) && p.type != PropType.Lantern) Session.Handle(PlayerInput.Hand(HandStep.Rest, p.id, p.pos));
        }

        void Forget()
        {
            foreach (var l in _loose) if (l.go) Destroy(l.go);
            _loose.Clear(); _held = null; _grip = Grip.None; _prop = null; _watch = null;
            _bees = null; _goats.Clear(); Caption = ""; _lit = _guest = _host = _act = -1; View.LightHeld = null;
        }

        /// <summary>Where the finger points, and where it has just been.</summary>
        void Point()
        {
            if (_grip == Grip.None) { if (_trail.Count > 0) _trail.Clear(); return; }
            Vector2 finger = Powers.PointerAt, pos = finger;
            bool holds = _grip == Grip.Hold && _held != null;
            if (Powers.ByTouch && (_grip == Grip.Hold || _grip == Grip.Light))
            {
                _above = Mathf.MoveTowards(_above, holds && _held.body.Make.carry > 0 ? 58 : 50, Time.unscaledDeltaTime * 260);
                pos = Lifted(pos);
            }
            var look = Rig.Cam.ScreenPointToRay(pos);
            if (!TerrainBuilder.Touch(look, out var at)) return;
            const float Edge = VillageLayout.WorldHalfSize - 12;
            at.x = Mathf.Clamp(at.x, -Edge, Edge); at.z = Mathf.Clamp(at.z, -Edge, Edge);
            float now = Time.unscaledTime;
            _trail.Add((now, at));      // (how fast the finger goes has nothing to do with what it passes)
            while (_trail.Count > 2 && now - _trail[0].t > 0.12f) _trail.RemoveAt(0);
            _goal = at; _over = float.MinValue;
            if (!holds) return;
            if (Meant(pos, finger, out var foot)) { _goal = foot; return; }
            // On the picture of a house the finger means the house, not the ground behind it: what it holds goes up the wall
            // and over the roof, and is never out of sight. What is carried hangs where the finger is, too, however near one looks.
            var make = _held.body.Make;
            var along = new Vector3(look.direction.x, 0, look.direction.z);
            if (View.MeetsHouse(look, at, out var spot, out float top))
            {
                bool roof = top - spot.y < 0.7f;
                _goal = roof ? spot : spot - along.normalized * (make.radius + 0.15f);
                if (make.Light) _over = roof ? top + make.radius + 0.1f : spot.y;
            }
            else if (make.carry > 0) _goal = at - along / Mathf.Max(0.35f, -look.direction.y) * (make.carry + make.radius);
        }

        // ------------------------------------------------------------------ one push in a challenge

        Prop _shoved; Body _shove; float _lift;

        /// <summary>
        /// In a challenge the rules say how far a push goes, and one of them may be all there is. The pebble goes along with the
        /// finger as far as that, but nothing has happened before it is let go. Where it would lie then comes back.
        /// </summary>
        public Vec2 Shove(Prop p, Vector2 finger)
        {
            if (_shoved != p) { _shoved = p; _lift = 0; var kind = Make.KindOf(p.type); _shove = new Body(kind, TerrainBuilder.Ground(p.pos) + Vector3.up * Make.Of(kind).radius); }
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            _lift = Mathf.MoveTowards(_lift, Powers.ByTouch ? 46 : 0, dt * 260);
            finger.y += Powers.Reach(_lift);
            var to = p.pos;
            if (TerrainBuilder.Raycast(Rig.Cam.ScreenPointToRay(finger), out var hit))
            {
                var goal = new Vec2(hit.x, hit.z); float far = Vec2.Distance(p.pos, goal);
                to = far > World.NudgeRange ? Vec2.Lerp(p.pos, goal, World.NudgeRange / far) : goal;
            }
            var was = _shove.at;
            _shove.at = Vector3.Lerp(was, TerrainBuilder.Ground(to) + Vector3.up * _shove.Make.radius, 1 - Mathf.Exp(-dt * 16));
            var moved = _shove.at - was; moved.y = 0;
            if (moved.sqrMagnitude > 1e-8f) _shove.turn = Quaternion.AngleAxis(moved.magnitude / _shove.Make.radius * Mathf.Rad2Deg, new Vector3(moved.z, 0, -moved.x).normalized) * _shove.turn;
            return to;
        }

        public void Unshove() { _shoved = null; _shove = null; }

        /// <summary>It goes back to where it lay, in a puff of dust: for another try.</summary>
        public void Return(Prop p, Vec2 to)
        {
            var from = TerrainBuilder.Ground(p.pos);
            if (!Session.Handle(PlayerInput.Hand(HandStep.Lift, p.id, p.pos)).ok) return;
            Session.Handle(PlayerInput.Hand(HandStep.Rest, p.id, to));
            View.Dust(from, 8); View.Dust(TerrainBuilder.Ground(to), 12);
            if (Audio) Audio.At("pop", TerrainBuilder.Ground(to), 0.5f, 0.1f);
        }

        /// <summary>How fast the finger was over the ground when it let go: a tenth of a second is long enough to mean it.</summary>
        Vector3 Flick()
        {
            if (_trail.Count < 2) return Vector3.zero;
            var (t0, a) = _trail[0]; var (t1, b) = _trail[_trail.Count - 1];
            var v = (b - a) / Mathf.Max(0.03f, t1 - t0); v.y = 0;
            return v;
        }

        void Take()
        {
            var p = _prop; var w = _world;
            _trail.Clear();
            if (p.type == PropType.ChapelBell) { _grip = Grip.Rope; _rung = false; Taken(p); return; }
            if (p.type == PropType.GoatGate) { _grip = Grip.Gate; _gateFrom = View.Toy(p.id)?.Open ?? 0; Taken(p); return; }
            var l = _held;
            if (l != null && !_loose.Contains(l)) { _grip = Grip.None; _held = null; return; }
            // (one of the barrels that are lying about is still part of the same act; anything else is a new push)
            if (l == null || !World.IsToy(p.type) || !World.IsInHand(p))
            {
                var place = l == null ? PlaceOf(p, _piece) : default;
                var lying = l == null && Down(p) ? View.Lying(p) : null;
                if (!Session.Handle(PlayerInput.Hand(HandStep.Lift, p.id, p.pos)).ok) { _grip = Grip.None; _held = null; return; }
                if (lying != null) l = Scattered(p, lying, _piece);
                l ??= Let(p, _piece, place.at, place.turn);
            }
            _held = l; _watch = null;
            var b = l.body;
            b.held = true; b.still = b.flying = false; b.under = 0; b.goal = _goal; b.v = Vector3.zero;
            l.Fresh();
            _grip = Grip.Hold;
            if (Audio) Audio.At(p.type == PropType.Laundry ? "flutter" : "pop", b.at, 0.5f, 0.08f);
            Taken(p);
        }

        void Taken(Prop p)
        {
            Caption = "";
            Kinds |= 1 << (int)p.type;
            OnTaken?.Invoke(p);
        }

        /// <summary>Which kinds of things the player has had in the hand since the game started: those need no more pointing out.</summary>
        public int Kinds { get; private set; }

        void Throw(bool thrown)
        {
            var l = _held; _held = null;
            if (l == null || !_loose.Contains(l)) return;
            var b = l.body;
            Roller.Release(b, thrown ? Flick() : Vector3.zero);
            l.age = 0;
            if (thrown) Aim(l);
            _watch = l; _watching = 0;
            if (b.Speed > 9 && Audio) Audio.At("whip", b.at, Mathf.InverseLerp(6, 26, b.Speed) * 0.7f, 0.1f);
        }

        /// <summary>For automatic play-throughs: what the hand is doing.</summary>
        public string Describe()
        {
            var sb = new System.Text.StringBuilder(System.FormattableString.Invariant($"{_grip} {(_prop != null ? _prop.type.ToString() : "-")} at {_goal.x:0.0} {_goal.z:0.0} lit {_lit} act {_act} guest {_guest} bees {(_bees != null ? 1 : 0)} goats {_goats.Count} caption '{Caption}'"));
            foreach (var l in _loose) sb.Append(System.FormattableString.Invariant($"; {l.body.Kind} {l.body.at.x:0.0} {l.body.at.y:0.0} {l.body.at.z:0.0} v {l.body.Speed:0.0} gone {l.body.gone:0} hits {l.hits}{(l.body.still ? " still" : l.body.held ? " held" : l.body.flying ? " flying" : "")}"));
            return sb.ToString();
        }

        // ------------------------------------------------------------------ what is fixed

        /// <summary>The rope goes with the finger, and the bell with the rope.</summary>
        void Rope()
        {
            var toy = View.Toy(_prop.id);
            if (toy == null) return;
            var d = Powers.PointerAt - _from;
            // down and to the side are both pulls; which side the bell goes to is a matter of which way the finger went
            float pull = d.x + (Mathf.Abs(d.x) < Mathf.Abs(d.y) ? Mathf.Sign(d.x == 0 ? 1 : d.x) * Mathf.Abs(d.y) * 0.8f : 0);
            float side = Vector3.Dot(Rig.Cam.transform.right, toy.Hinge.along) >= 0 ? 1 : -1;
            float to = Mathf.Clamp(pull / Powers.Reach(70), -1.15f, 1.15f) * 52f * side;
            toy.Hold(to);
            if (_rung || Mathf.Abs(to) < 26f) return;
            _rung = true;
            if (_world.CanLift(_prop)) Session.Handle(PlayerInput.Hand(HandStep.Lift, _prop.id, _prop.pos));
        }

        /// <summary>The gate goes with the finger. Half open is open, as far as goats are concerned.</summary>
        void Gate()
        {
            var toy = View.Toy(_prop.id);
            if (toy == null) return;
            var (hinge, along) = toy.Hinge;
            var way = _goal - hinge; way.y = 0;
            // it turns towards the finger; a finger that went right across it has pushed it, too
            float open = way.sqrMagnitude > 0.2f ? Mathf.Abs(Vector3.SignedAngle(along, way, Vector3.up)) / 112f : _gateFrom;
            open = Mathf.Clamp01(Mathf.Max(open, Vector2.Distance(Powers.PointerAt, _from) / Powers.Reach(110) * 0.9f + (_gateFrom > 0.5f ? 0.2f : 0)));
            toy.Hold(open);
            if (toy.Open < 0.45f || !_world.CanLift(_prop)) return;
            if (!Session.Handle(PlayerInput.Hand(HandStep.Lift, _prop.id, _prop.pos)).ok) return;
            LetOut(_prop, hinge + along * 1.2f);
            if (Audio) Audio.At("baa", hinge, 1, 0.1f);
        }

        // ------------------------------------------------------------------ the camera

        Loose _watch; float _watching;

        /// <summary>
        /// Near the edge of the screen the village moves along under the finger, so nothing is ever out of reach: a pebble can
        /// be pushed from one end of the valley to the other. What has been thrown is kept in sight until it lies still, or
        /// until the player has something better to do.
        /// </summary>
        void Watch(float dt)
        {
            if (Holding) { Calm(Powers.PointerAt, !_kept); _kept = true; Keep(Powers.PointerAt, 5.5f, dt, true); return; }
            _kept = false;
            if (_watch == null) return;
            _watching += dt;
            if (!_loose.Contains(_watch) || _watch.body.still || Rig.MovedSince(Time.unscaledTime - _watching) || Session.Director.On) { _watch = null; return; }
            var s = Rig.Cam.WorldToScreenPoint(_watch.body.at);
            if (s.z > 0) Keep(s, 4f, dt, false);
        }

        Rect _calm; bool _kept;      // as long as the finger is in here, the village stays where it is

        /// <summary>
        /// Whoever takes hold of something close to the edge hardly wants to go there. The edge begins to pull once they have
        /// moved towards it, or have been away from it.
        /// </summary>
        void Calm(Vector2 pos, bool fresh)
        {
            float w = Frame.Width, h = Frame.Height, r = Powers.Reach(8);
            var now = Rect.MinMaxRect(Mathf.Min(w * 0.2f, pos.x - r), Mathf.Min(h * 0.3f, pos.y - r), Mathf.Max(w * 0.8f, pos.x + r), Mathf.Max(h * 0.76f, pos.y + r));
            _calm = fresh ? now : Rect.MinMaxRect(Mathf.Max(_calm.xMin, now.xMin), Mathf.Max(_calm.yMin, now.yMin), Mathf.Min(_calm.xMax, now.xMax), Mathf.Min(_calm.yMax, now.yMax));
        }

        void Keep(Vector2 pos, float eager, float dt, bool finger)
        {
            if (GameSettings.ReduceMotion && !finger) return;
            float w = Frame.Width, h = Frame.Height;
            // buttons and bars lie along the top and the bottom
            var inside = finger ? new Vector2(Mathf.Clamp(pos.x, _calm.xMin, _calm.xMax), Mathf.Clamp(pos.y, _calm.yMin, _calm.yMax))
                : new Vector2(Mathf.Clamp(pos.x, w * 0.2f, w * 0.8f), Mathf.Clamp(pos.y, h * 0.3f, h * 0.76f));
            if ((inside - pos).sqrMagnitude < 1) return;
            var cam = Rig.Cam;
            if (!TerrainBuilder.Raycast(cam.ScreenPointToRay(pos), out var a) || !TerrainBuilder.Raycast(cam.ScreenPointToRay(inside), out var b)) return;
            var by = a - b; by.y = 0;
            float most = 30f * Mathf.Clamp(Rig.Distance / 54f, 0.6f, 2.5f);
            Rig.Carry(Vector3.ClampMagnitude(by * eager, most) * dt);
        }
    }
}
