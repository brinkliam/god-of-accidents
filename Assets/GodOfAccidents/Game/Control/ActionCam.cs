using System.Collections.Generic;
using GOA.Sim;
using UnityEngine;

namespace GOA.Game
{
    /// <summary>
    /// Keeps the fun in the picture. When the player sets something off, the camera goes along: with whatever is rolling
    /// or running at people, or to where they are falling over. Once it is quiet, it goes back to the view the player had,
    /// unless a chase has ended far away among more people than there are at home.
    /// Any touch of the camera by the player ends it at once. It never runs with "Reduce motion" on.
    /// </summary>
    public sealed class ActionCam
    {
        /// <summary>For how many seconds something that happened is worth looking at.</summary>
        const float Fresh = 2.6f;
        /// <summary>For how many seconds nothing may happen before the camera goes home.</summary>
        const float Quiet = 1.8f;
        /// <summary>What happens this close together is one thing to look at (metres).</summary>
        const float Together = 9f;

        public bool On { get; private set; }

        /// <summary>For how many seconds people who lie about in a heap are worth looking at, and for how many of them more than anything else.</summary>
        const float Heap = 7f, Best = 2.5f;

        struct Spot { public Vector3 at; public float when, weight; }
        readonly List<Spot> _hot = new List<Spot>();
        readonly List<Spot> _fallen = new List<Spot>();
        Vector3 _at, _goal, _speed, _homeAt;
        float _homeDist, _homeYaw, _homePitch, _dist, _yaw, _pitch;
        float _clock;        // seconds that the village has been moving: a pause doesn't count
        float _begunAt;      // on the player's clock
        float _holdUntil, _lastSeen, _nextChoice, _nextLook;
        float? _lookYaw, _lookPitch;
        Vector3 _anchor;     // where it began
        float _leash, _room; // how far from there anything still belongs to it, and how much more there is to see than usual

        /// <summary>
        /// The player has just set something off here. <paramref name="hold"/>: how long to stay even if nothing happens.
        /// <paramref name="leash"/>: somebody laughing further away than this has nothing to do with it.
        /// <paramref name="room"/>: metres further back than usual, for things that are large.
        /// </summary>
        public void Begin(CameraRig rig, Vector3 at, float hold, float leash, float room = 0)
        {
            if (GameSettings.ReduceMotion || !GameSettings.Cinematics) { On = false; return; }
            if (!On)
            {
                _homeAt = rig.Target; _homeDist = rig.Distance; _homeYaw = rig.Yaw; _homePitch = rig.Pitch;
                _at = rig.Target; _speed = Vector3.zero; _dist = rig.Distance; _yaw = rig.Yaw; _pitch = rig.Pitch;
                _lookYaw = _lookPitch = null;
            }
            On = true;
            rig.TakeOver();
            _hot.Clear(); _fallen.Clear();
            _goal = _anchor = at; _leash = leash; _room = room;
            _begunAt = Time.unscaledTime;
            _lastSeen = _clock;
            _holdUntil = _clock + hold;
            _nextChoice = _nextLook = 0;
        }

        public void Stop() { On = false; _hot.Clear(); }

        /// <summary>Something happened that goes back to the player.</summary>
        public void Event(SimEvent e)
        {
            if (!On || !e.hasPos) return;
            int worth = ScoreKeeper.Worth(e);
            if (worth <= 0) return;
            var at = TerrainBuilder.Ground(e.pos);
            if (Flat(at - _anchor) > _leash) return;
            // people going down are worth more of the picture than people talking about it
            bool talk = !ScoreKeeper.IsFall(e) && (e.type == SimEventType.Laughter || e.type == SimEventType.Meeting || e.type == SimEventType.Quarrel || e.type == SimEventType.Friendship);
            _hot.Add(new Spot { at = at, when = _clock, weight = Mathf.Clamp(worth / 25f, 0.4f, 4f) * (talk ? 0.35f : 1f) });
            _lastSeen = _clock;
            if (_hot.Count > 60) _hot.RemoveAt(0);
            if (ScoreKeeper.IsFall(e)) { _fallen.Add(new Spot { at = at, when = _clock }); if (_fallen.Count > 60) _fallen.RemoveAt(0); }
        }

        /// <summary>Once a frame while the village moves. <paramref name="t"/>: the moment on the screen.</summary>
        public void Tick(World w, CameraRig rig, double t, float dt, bool upright)
        {
            if (!On) return;
            float now = _clock += dt;
            if (rig.MovedSince(_begunAt)) { Stop(); return; }   // the player wants to look at something else
            for (int i = _hot.Count - 1; i >= 0; i--) if (now - _hot[i].when > Fresh) _hot.RemoveAt(i);

            float spread = 0;
            if (now >= _nextChoice) { _nextChoice = now + 0.2f; Choose(w, t, now); }
            foreach (var h in _hot) if (Flat(h.at - _goal) < Together * 1.6f) spread = Mathf.Max(spread, Flat(h.at - _goal));

            if (now - _lastSeen > Quiet && now > _holdUntil)
            {
                On = false; _hot.Clear();
                // back to where the player was, unless that is nearly here
                float way = Flat(_homeAt - _at);
                bool stay = way > 22f && Around(w, t, _at) > Around(w, t, _homeAt) + 1;
                if (stay) rig.FocusOn(_at, Mathf.Clamp(_homeDist, 30f, 44f), 1.2f, _yaw, Mathf.Max(_homePitch, 40f));
                else if (way > 9f || Mathf.Abs(_homeDist - _dist) > 14f) rig.FocusOn(_homeAt, _homeDist, 1.5f, _homeYaw, _homePitch);
                return;
            }

            _at = Vector3.SmoothDamp(_at, _goal, ref _speed, 0.5f, 34f, dt);
            float wide = upright ? 31f : 24f;   // near enough to see their faces
            float want = Mathf.Min(48f, Mathf.Clamp(_homeDist, 20f, wide) + spread * 0.7f + _room);
            float k = 1 - Mathf.Exp(-dt * 2.4f);
            _dist = Mathf.Lerp(_dist, want, k);
            if (now >= _nextLook)
            {
                // a direction from which no house is in the way or fills the picture; it only changes when it has to
                _nextLook = now + 0.7f;
                float steep = Mathf.Max(_homePitch, 45f), look = _lookYaw ?? _homeYaw, down = _lookPitch ?? steep;
                if (!_lookYaw.HasValue || rig.Hidden(_goal, want, look, down) > 0.25f || rig.Roofs(_goal, want, look, down) > 0.45f) { var (y, p) = rig.Clearest(_goal, want, _lookYaw ?? _homeYaw, steep); _lookYaw = y; _lookPitch = p; }
            }
            _yaw = Mathf.MoveTowardsAngle(_yaw, _lookYaw.Value, dt * 55f);
            _pitch = Mathf.Lerp(_pitch, _lookPitch.Value, k);
            rig.TakeOver();
            rig.Target = _at; rig.Distance = _dist; rig.Yaw = _yaw; rig.Pitch = _pitch;
        }

        static float Flat(Vector3 v) => Mathf.Sqrt(v.x * v.x + v.z * v.z);

        /// <summary>How many people are out and about near here.</summary>
        static int Around(World w, double t, Vector3 at)
        {
            int n = 0;
            foreach (var c in w.Citizens) if (c.IsActive && w.IsAwakeOutside(c)) { var p = w.PositionAt(c, t); if ((p.x - at.x) * (p.x - at.x) + (p.z - at.z) * (p.z - at.z) < 14f * 14f) n++; }
            return n;
        }

        /// <summary>The best thing to look at: where most is happening, or what is about to run into somebody.</summary>
        void Choose(World w, double t, float now)
        {
            float best = 0; var at = _goal; bool any = false;
            void Offer(Vector3 p, float worth)
            {
                if (Flat(p - _goal) < Together) worth *= 1.5f;   // no hopping about between two things that are as good
                if (worth <= best) return;
                best = worth; at = p; any = true;
            }
            foreach (var h in _hot)
            {
                float sum = 0; var mid = Vector3.zero;
                foreach (var o in _hot)
                {
                    if (Flat(o.at - h.at) > Together) continue;
                    float v = o.weight * (1 - (now - o.when) / Fresh * 0.7f);
                    sum += v; mid += o.at * v;
                }
                if (sum > 0) Offer(mid / sum, sum);
            }
            // eighteen people on their backs are a better picture than one melon that rolls away from them
            foreach (var h in _fallen)
            {
                if (now - h.when > Heap) continue;
                float sum = 0; var mid = Vector3.zero;
                foreach (var o in _fallen)
                {
                    if (now - o.when > Heap || Flat(o.at - h.at) > Together) continue;
                    float v = 0.5f * (1 - Mathf.Max(0, now - o.when - Best) / (Heap - Best));
                    sum += v; mid += o.at * v;
                }
                if (sum > 0.8f) Offer(mid / sum, sum);
            }
            foreach (var r in w.Runners)
            {
                if (r.done || t < r.start || t >= r.end || !Ours(w, r.causeEventId)) continue;
                // where it will be in a moment, so the camera is there with it
                var p = w.RunnerPosition(r, t + 90);
                float worth = r.aim >= 0 ? 1.1f : 0.35f; int near = 0;
                foreach (var c in w.Citizens) if (near < 3 && c.IsActive && w.IsAwakeOutside(c) && !r.hit.Contains(c.id) && Vec2.Distance(w.PositionAt(c, t), p) < 7f) { worth += 0.8f; near++; }
                if (worth > 1f) _lastSeen = now;
                Offer(TerrainBuilder.Ground(p), worth);
            }
            if (!any) return;   // stay with the last thing there was to see
            _goal = at;
        }

        static bool Ours(World w, int cause)
        {
            var e = cause >= 0 ? w.Ledger.Get(cause) : null;
            return e != null && (e.IsIntervention || e.roots.Length > 0);
        }

        // ------------------------------------------------------------------ how long each of them deserves

        /// <summary>Where to look when a toy goes off, for how long at least, and how far from there things still belong to it.</summary>
        public static (Vector3 at, float hold, float leash) For(Prop toy)
        {
            switch (toy.type)
            {
                case PropType.ChapelBell: return (TerrainBuilder.Ground(VillageLayout.BellCrowd), 9f, 45f);   // everybody has to get there first
                case PropType.MelonStall: return (TerrainBuilder.Ground(VillageLayout.MelonPatch), 6.5f, 20f);
                case PropType.ShopSign: return (TerrainBuilder.Ground(toy.pos), 4f, 16f);
                case PropType.Beehive: case PropType.Laundry: return (TerrainBuilder.Ground(toy.pos), 5f, 40f);
                default: return (TerrainBuilder.Ground(toy.pos), 3.5f, 200f);   // barrels and goats go where they like
            }
        }

        public static float HoldFor(PowerType miracle) => miracle switch
        {
            PowerType.DanceFever => 8f, PowerType.CoinShower => 8f, PowerType.FrogRain => 6.5f, PowerType.ShootingStar => 7f, PowerType.Stampede => 5f, _ => 4.5f,
        };

        /// <summary>A miracle is where it is worked; only a stampede goes through the whole village.</summary>
        public static float LeashFor(PowerType miracle) => miracle == PowerType.Stampede ? 200f : Miracles.Of(miracle).radius + 8f;
    }
}
