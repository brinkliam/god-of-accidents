using System.Collections.Generic;
using GOA.Sim;
using UnityEngine;

namespace GOA.Game
{
    /// <summary>
    /// One villager as the player sees them: what they wear, which baked movement they are in the middle of, what they carry,
    /// and little scenes acted out when something happens to them (falling over, arguing, dancing for joy). The simulation
    /// knows nothing of any of this; it only says where they are and what they are up to.
    /// </summary>
    public sealed class CitizenView : MonoBehaviour
    {
        public int citizenId;
        /// <summary>Shared puff emitter for footsteps (set by the world view).</summary>
        public static ParticleSystem StepDust;
        public static Vector3 CameraPos;
        public static Quaternion CameraFacing = Quaternion.identity;
        public static Crowd Crowd;
        public static Sprites Sprites;
        public static Herd Herd;
        /// <summary>Beyond this many metres the simpler bodies are drawn; within it, hats and tools cast shadows too.</summary>
        public static float DetailDistance = 60f;
        /// <summary>Soft round shadows under the feet for devices without real ones close by.</summary>
        public static bool BlobShadows = true;
        /// <summary>Villagers are drawn a little larger than life, and larger still from high up, so they stay readable.</summary>
        public const float BaseChunk = 1.12f;
        /// <summary>How much larger than life to draw somebody this far from the camera.</summary>
        public static float Chunk(float away) => BaseChunk * Mathf.Lerp(1f, 2.5f, Mathf.InverseLerp(28f, 230f, away));

        // looks
        int _rig, _builtAge = -1, _age;
        Occupation _builtFor = (Occupation)(-1);
        string _who;
        Mesh _body, _bodyFar, _tool, _load, _plough, _sheaf, _lantern, _bucket, _frog, _sheet;
        string _toolClips = "";
        bool _toolWalks, _loadInArms, _hasHat;
        readonly List<Mesh> _worn = new List<Mesh>();
        Vector4 _dyes;
        float _accent, _shoes, _head = 1.12f, _size = 1f;

        // movement
        People.Clip _clip, _before;
        float _u, _uBefore, _mix, _mixTime = 0.2f;
        float _yaw, _display = BaseChunk, _clock, _lastStep;
        Vector3 _lastPos, _offset;
        bool _hasLast;
        Vector3? _face;
        float _faceTimer;

        // scenes
        struct Beat { public People.Clip clip; public float secs, from, to; public bool loop; public float hop; }
        readonly List<Beat> _beats = new List<Beat>();
        float _beatTime, _flash;
        bool _fell;
        Vector3 _scenePos, _knock;
        /// <summary>Whether somebody who is sent flying would end up in a wall here (set by the world view).</summary>
        public static System.Func<Vector3, bool> Wall = _ => false;

        // feelings over the head
        Feeling _feeling; float _feelTime = 99, _feelFor;
        float _frogUntil, _sheetUntil, _beesUntil, _hatUntil, _melonUntil;

        public bool Visible { get; private set; }
        public bool Acting => _beats.Count > 0;
        /// <summary>Off their feet: in the air, on the ground, or just getting up.</summary>
        public bool Down => _fell && _beats.Count > 1;
        /// <summary>How they are walking right now, in metres a second.</summary>
        public Vector3 Going { get; private set; }
        public float Height => People.Height(_rig) * _size * _display;
        public Vector3 HeadPosition => transform.position + Vector3.up * Height;

        public static CitizenView Create(Transform parent, Citizen c, long now)
        {
            var go = new GameObject("Citizen_" + c.firstName + "_" + c.id);
            go.transform.SetParent(parent, false);
            var v = go.AddComponent<CitizenView>();
            v.citizenId = c.id;
            v._yaw = c.id * 77 % 360;
            v._clock = c.id * 1.7f;
            v.Rebuild(c, now);
            return v;
        }

        // ------------------------------------------------------------------ looks

        static readonly Color Leather = new Color(0.33f, 0.22f, 0.15f), Boots = new Color(0.22f, 0.16f, 0.12f), Cream = new Color(0.88f, 0.83f, 0.70f);
        static readonly Color[] Trousers = { new Color(0.36f, 0.28f, 0.22f), new Color(0.27f, 0.29f, 0.34f), new Color(0.42f, 0.36f, 0.27f), new Color(0.30f, 0.24f, 0.26f), new Color(0.33f, 0.36f, 0.30f) };
        static readonly Color[] Cloth =
        {
            new Color(0.24f, 0.42f, 0.63f), new Color(0.70f, 0.27f, 0.22f), new Color(0.32f, 0.52f, 0.29f), new Color(0.80f, 0.56f, 0.22f), new Color(0.46f, 0.30f, 0.52f),
            new Color(0.20f, 0.48f, 0.49f), new Color(0.74f, 0.42f, 0.24f), new Color(0.76f, 0.44f, 0.52f), new Color(0.44f, 0.49f, 0.24f), new Color(0.36f, 0.39f, 0.52f),
            new Color(0.60f, 0.21f, 0.33f), new Color(0.85f, 0.70f, 0.36f),
        };
        static readonly Color[] Accents = { new Color(0.89f, 0.84f, 0.72f), new Color(0.76f, 0.30f, 0.25f), new Color(0.34f, 0.45f, 0.62f), new Color(0.86f, 0.66f, 0.28f), new Color(0.40f, 0.55f, 0.38f) };

        static int AgeBucket(int age) => age < 5 ? age : age < 14 ? 5 + age : age < 60 ? 30 : 31;

        public void Rebuild(Citizen c, long now)
        {
            int age = _age = c.AgeYears(now);
            _builtFor = c.occupation; _builtAge = AgeBucket(age);
            _rig = c.female ? 1 : 0;
            _who = c.female ? "woman/" : "man/";
            _size = age < 5 ? 0.42f + age * 0.035f : age < 14 ? 0.6f + (age - 5) * 0.033f : age < 17 ? 0.94f : 1f;
            _head = age < 5 ? 1.55f : age < 14 ? 1.42f - (age - 5) * 0.025f : 1.13f;

            var rng = new System.Random(c.outfitSeed * 31 + 7);
            T Any<T>(params T[] of) => of[rng.Next(of.Length)];
            var skin = Palette.Skin[c.skinTone % Palette.Skin.Length];
            var hair = age >= 58 ? Color.Lerp(Palette.Hair[5], Color.white, (float)rng.NextDouble() * 0.45f) : Palette.Hair[c.hairColor % Palette.Hair.Length];
            var shirt = Cloth[rng.Next(Cloth.Length)];
            var legs = Trousers[rng.Next(Trousers.Length)];
            var accent = Accents[rng.Next(Accents.Length)];
            var shoes = Any(Leather, Boots, new Color(0.40f, 0.27f, 0.17f));
            bool f = c.female, child = age < 14;
            string outfit = f ? Any("skirt", "skirt", "tunic", "skirt") : Any("tunic", "tunic", "plain");
            _worn.Clear();
            void Wear(string what) { var m = People.Mesh(_who + what); if (m) _worn.Add(m); }
            string hat = null, tool = null; _toolClips = ""; _toolWalks = false;
            bool cape = false;
            switch (c.occupation)
            {
                case Occupation.Farmer: hat = rng.NextDouble() < 0.8 ? "hat_straw" : f ? "kerchief" : "cap"; tool = "hoe"; _toolClips = "harvest"; break;
                case Occupation.Shepherd: hat = Any("hat_felt", "hat_straw"); tool = "crook"; _toolWalks = true; cape = rng.NextDouble() < 0.5; break;
                case Occupation.Fisher: hat = Any("hat_straw", "cap"); outfit = f ? "tunic" : "plain"; tool = "rod"; _toolClips = "fish"; break;
                case Occupation.Smith: outfit = "apron"; accent = new Color(0.36f, 0.25f, 0.18f); shirt = Any(new Color(0.55f, 0.50f, 0.44f), new Color(0.62f, 0.28f, 0.22f)); tool = "hammer"; _toolClips = "hammer fix_low"; break;
                case Occupation.Shopkeeper: outfit = "apron"; accent = Any(new Color(0.88f, 0.84f, 0.74f), new Color(0.38f, 0.55f, 0.40f)); if (f) hat = "kerchief"; break;
                case Occupation.Innkeeper: outfit = "apron"; accent = new Color(0.91f, 0.87f, 0.78f); if (f) hat = "kerchief"; break;
                case Occupation.Miller: outfit = "apron"; accent = new Color(0.90f, 0.88f, 0.82f); shirt = new Color(0.72f, 0.70f, 0.64f); hat = "cap"; break;
                case Occupation.Merchant: outfit = f ? "skirt" : "tunic"; shirt = new Color(0.66f, 0.17f, 0.20f); accent = new Color(0.86f, 0.64f, 0.24f); hat = "hat_felt"; cape = true; break;
                case Occupation.Priest: outfit = "robe"; shirt = new Color(0.86f, 0.82f, 0.72f); accent = new Color(0.55f, 0.42f, 0.24f); hat = "hood"; break;
                case Occupation.Scholar: outfit = "robe"; shirt = Any(new Color(0.24f, 0.30f, 0.50f), new Color(0.30f, 0.42f, 0.36f)); accent = new Color(0.84f, 0.68f, 0.34f); hat = "cap"; break;
                case Occupation.Elder: outfit = "robe"; shirt = new Color(0.42f, 0.24f, 0.46f); accent = new Color(0.86f, 0.70f, 0.32f); cape = true; tool = "staff"; _toolWalks = true; break;
                case Occupation.Tinkerer: outfit = "apron"; accent = new Color(0.55f, 0.38f, 0.22f); hat = "goggles"; tool = "hammer"; _toolClips = "hammer fix_low"; break;
                case Occupation.Woodcutter: outfit = f ? "tunic" : Any("tunic", "plain"); shirt = Any(new Color(0.66f, 0.24f, 0.20f), new Color(0.30f, 0.45f, 0.30f)); hat = "cap"; tool = "axe"; _toolClips = "chop"; break;
                case Occupation.Builder: outfit = f ? "tunic" : "plain"; hat = Any("cap", "hat_felt"); tool = "hammer"; _toolClips = "hammer fix_low"; break;
                default: if (!child && rng.NextDouble() < 0.35) hat = f ? "kerchief" : "cap"; break;
            }
            if (child) { hat = age >= 6 && rng.NextDouble() < 0.3 ? Any("cap", "hat_straw") : null; cape = false; }
            if (age >= 68 && !f && outfit != "apron") outfit = "robe";

            _body = People.Mesh(_who + outfit);
            _bodyFar = People.Mesh(_who + outfit + ".far");
            if (hat != null) Wear(hat);
            _hasHat = _worn.Count > 0;
            if (cape) Wear("cape");
            if (f && hat != "hood") Wear(age < 25 || rng.NextDouble() < 0.35 ? "braid" : "bun");
            if (!f && age >= 20 && hat != "goggles")
            {
                double beard = age >= 58 ? 0.8 : c.occupation == Occupation.Woodcutter || c.occupation == Occupation.Smith ? 0.8 : 0.35;
                if (rng.NextDouble() < beard) Wear(age >= 58 && rng.NextDouble() < 0.7 ? "beard_long" : "beard");
            }
            _tool = tool != null && !child ? People.Mesh(_who + tool) : null;
            string load = c.occupation == Occupation.Merchant ? "pack" : c.occupation == Occupation.Woodcutter ? "logs"
                : c.occupation == Occupation.Fisher ? "bucket" : f ? "basket" : c.id % 3 == 0 ? "basket" : "sack";
            _load = child ? null : People.Mesh(_who + load); _loadInArms = load == "basket";
            _sheaf = People.Mesh(_who + "sheaf"); _plough = People.Mesh(_who + "plough");
            _lantern = child ? null : People.Mesh(_who + "lantern"); _bucket = People.Mesh(_who + "bucket");
            _frog = People.Mesh(_who + "frog"); _sheet = People.Mesh(_who + "sheet");
            _dyes = new Vector4(People.Pack(skin), People.Pack(hair), People.Pack(shirt), People.Pack(legs));
            _accent = People.Pack(accent); _shoes = People.Pack(shoes);
            _clip = _before = null; _mix = 0;
        }

        // ------------------------------------------------------------------ scenes

        People.Clip Clip(string name) => People.Get(_rig, name);

        void Add(string clip, float secs, float from = 0, float to = 1, float hop = 0)
        {
            var c = Clip(clip);
            _beats.Add(new Beat { clip = c, secs = secs, from = from, to = to, loop = c.Loop, hop = hop });
        }

        void Begin(bool fate)
        {
            _beats.Clear(); _beatTime = 0; _fell = false;
            _scenePos = transform.position; _knock = Vector3.zero;
            if (fate) _flash = 1f;
        }

        /// <summary>Drop everything and do this for a while (a movement by name).</summary>
        public void Act(string clip, float secs, bool fate = false, string then = null, float thenSecs = 0)
        {
            if (!Visible || (_fell && _beats.Count > 1)) return;   // nobody chats flat on their back
            Begin(fate);
            Add(clip, secs);
            if (then != null) Add(then, thenSecs);
        }

        /// <summary>Over they go. Which way depends on the number; afterwards they pick themselves up, dazed or cross.</summary>
        public void Fall(int way, bool fate, bool hurt = false)
        {
            if (!Visible) return;
            Begin(fate); _fell = true;
            switch (((way % 4) + 4) % 4)
            {
                case 0: Add("fall_front", 1.5f, 0.3f, 0.85f); Add("fall_front", 0.7f, 0.85f, 1f); Add("fall_front", 1.3f, 0.86f, 0.28f); break;
                case 1: Add("fall_back", 1.5f, 0.04f, 1f); Add("get_up", 1.5f); break;
                case 2: Add("fall_side", 1.4f, 0.2f, 1f); Add("get_up", 1.6f); break;
                default: Add("roll", 1.5f); break;
            }
            Add(hurt ? "cry" : way % 3 == 0 ? "angry" : way % 3 == 1 ? "dizzy" : "confused", 1.3f);
            Feel(Feeling.Dizzy, 3.2f);
        }

        /// <summary>Sent flying: a somersault through the air, a hard landing, a slow way back up.</summary>
        public void Fly(float height, bool fate)
        {
            if (!Visible) return;
            Begin(fate); _fell = true;
            float air = Mathf.Clamp(0.55f + height * 0.16f, 0.7f, 1.5f);
            _beats.Add(new Beat { clip = Clip("tumble"), secs = air, from = 0, to = Mathf.Max(1, Mathf.Round(air / 0.75f)), loop = false, hop = height });
            Add("fall_back", 0.7f, 0.42f, 1f);
            Add("get_up", 1.6f);
            Add("dizzy", 1.5f);
            Feel(Feeling.Dizzy, 4f);
        }

        /// <summary>Whatever ran into them takes them along: this way, about so many metres.</summary>
        public void Knock(Vector3 along, float metres)
        {
            along.y = 0;
            if (!_fell || !Acting || along.sqrMagnitude < 1e-4f) return;
            along.Normalize();
            _knock = along * (metres * KnockFades);
            _yaw = Mathf.Atan2(-along.x, -along.z) * Mathf.Rad2Deg;   // over backwards, looking at what did it
            _face = transform.position - along * 6f; _faceTimer = 4f;
        }
        const float KnockFades = 2.6f;

        /// <summary>Show a feeling over the head for a few seconds.</summary>
        public void Feel(Feeling f, float secs) { _feeling = f; _feelTime = 0; _feelFor = secs; }
        /// <summary>Nothing is floating over their head.</summary>
        public bool Quiet => _feelTime >= _feelFor;

        /// <summary>A frog on the head (it rained frogs), or a bedsheet over it (the washing line came down).</summary>
        public void Wear(bool frog, float secs) { if (frog) _frogUntil = Time.time + secs; else _sheetUntil = Time.time + secs; }
        /// <summary>Half a melon, worn like a helmet.</summary>
        public void Melon(float secs) => _melonUntil = Time.time + secs;
        /// <summary>Bees round the head.</summary>
        public void Bees(float secs) => _beesUntil = Time.time + secs;
        /// <summary>Their hat goes on ahead, just out of reach.</summary>
        public void ChaseHat(float secs) => _hatUntil = Time.time + secs;
        /// <summary>Turn towards something and keep looking at it.</summary>
        public void LookAt(Vector3 at, float secs) { _face = at; _faceTimer = secs; }

        // ------------------------------------------------------------------ every frame

        public void SetVisible(bool v) => Visible = v;

        static float Hash(int a, int b)
        {
            uint h = (uint)(a * 374761393 + b * 668265263); h = (h ^ (h >> 13)) * 1274126177u; h ^= h >> 16;
            return (h & 0xFFFFFF) / (float)0x1000000;
        }

        string Pick(int slot, params string[] of) => of[Mathf.Min(of.Length - 1, (int)(Hash(citizenId * 7 + 3, slot) * of.Length))];

        /// <summary>What this person's body is doing when they are not on the move.</summary>
        string Doing(World w, Citizen c, double t, bool ploughing)
        {
            int slot = Mathf.FloorToInt(_clock / 4.6f);
            int slow = Mathf.FloorToInt(_clock / 9f);
            bool old = _age >= 60, child = _age < 14;
            var a = c.activity;
            switch (a.kind)
            {
                case ActivityKind.Sleep: return "sleep";
                case ActivityKind.Recover: return "sit_ground";
                case ActivityKind.Eat: return a.nodeId >= 0 && w.Nav.Node(a.nodeId).kind == NodeKind.Field ? "sit_ground" : "interact";
                case ActivityKind.Pray: return "pray";
                case ActivityKind.Distracted: return "wonder";
                case ActivityKind.FightFire: return "bucket";
                case ActivityKind.Flee: return "cower";
                case ActivityKind.Study: return Pick(slot, "listen", "wonder", "listen", "interact");
                case ActivityKind.Trade: return Pick(slot, "interact", "listen", "greet", "interact", "arms_folded");
                case ActivityKind.Fetch: return Pick(slot, "pick_up", "confused", "pick_up");
                case ActivityKind.Festival:
                    return old ? Pick(slow, "clap", "dance_hip", "clap", "cheer_one") : Pick(slow, "dance_charleston", "dance_hip", "dance_pump", "clap", "dance_hip", "cheer", "dance_charleston");
                case ActivityKind.Play:
                    return Pick(slot, "cheer", "dance_pump", "cheer_one", "roll", "victory", "dance_charleston", "clap");
                case ActivityKind.Socialize:
                    return Pick(slot, "greet", "listen", "interact", "listen", "clap", "no", "arms_folded", "listen", "cheer_one");
                case ActivityKind.Build:
                    return Pick(slow, "hammer", "fix_low", "hammer", "dig");
                case ActivityKind.Work:
                    if (ploughing) return "plough";
                    bool field = a.nodeId >= 0 && w.Nav.Node(a.nodeId).kind == NodeKind.Field;
                    switch (c.occupation)
                    {
                        case Occupation.Farmer:
                        case Occupation.Builder:
                        case Occupation.Miller:
                            if (!field) return Pick(slot, "pick_up", "interact", "pick_up");
                            var season = SimTime.SeasonOf((long)t);
                            return season == Season.Spring ? Pick(slow, "plant", "plant", "dig") : SimTime.IsHarvest((long)t) ? "harvest" : Pick(slow, "harvest", "dig", "harvest");
                        case Occupation.Smith: return Pick(slow, "hammer", "hammer", "fix_low");
                        case Occupation.Tinkerer: return Pick(slow, "fix_low", "hammer", "wonder");
                        case Occupation.Woodcutter: return "chop";
                        case Occupation.Fisher: return "fish";
                        case Occupation.Shepherd: return Pick(slow, "idle", "arms_folded", "listen");
                        case Occupation.Priest: return Pick(slow, "pray", "bow", "pray");
                        case Occupation.Shopkeeper:
                        case Occupation.Innkeeper: return Pick(slot, "interact", "greet", "arms_folded", "interact");
                        default: return Pick(slot, "interact", "listen", "idle");
                    }
                default:
                    if (c.mood < 0.25f) return Pick(slow, "cry", "arms_folded", "idle");
                    return child ? Pick(slot, "idle", "cheer_one", "listen", "dance_pump") : Pick(slow, "idle", "arms_folded", "idle", "listen");
            }
        }

        public void Tick(World w, Citizen c, double t, float dt, float simSpeed)
        {
            int age = c.AgeYears((long)t);
            if (c.occupation != _builtFor || AgeBucket(age) != _builtAge) Rebuild(c, (long)t);
            _age = age;
            bool show = c.IsActive && c.activity != null && !w.IsIndoors(c);
            if (show != Visible) { Visible = show; if (!show) _beats.Clear(); }
            if (!show) { _hasLast = false; return; }

            float pace = simSpeed <= 0 ? 0 : Mathf.Clamp(simSpeed / 120f, 1f, 2.2f);   // paused: everyone stops mid-step
            float step = dt * pace;
            _clock += step;
            var act = c.activity;
            var kind = act.kind;

            // ---- where they are
            var p2 = w.PositionAt(c, t);
            var home = TerrainBuilder.Ground(p2.x, p2.z);
            bool farmer = c.occupation == Occupation.Farmer;
            bool ploughing = farmer && (kind == ActivityKind.Work || (kind == ActivityKind.Travel && act.pathLength < 8f))
                && SimTime.IsPloughing((long)t) && act.nodeId >= 0 && w.Nav.Node(act.nodeId).kind == NodeKind.Field;
            if (ploughing && kind == ActivityKind.Work)
            {
                // walk the plough up and down a furrow either side of the work spot
                float run = Mathf.PingPong((float)(t / 300.0) + c.id * 0.37f, 2f) - 1f;
                home = TerrainBuilder.Ground(p2.x + run * 3.5f, p2.z + (c.id % 3 - 1) * 0.6f);
            }
            else if (kind == ActivityKind.Play && !Acting)
            {
                // children tear about in circles between games
                int game = Mathf.FloorToInt(_clock / 7f);
                if (Hash(c.id, game) < 0.6f)
                {
                    float r = 1.6f + Hash(c.id, 5) * 1.6f, ang = _clock * (c.id % 2 == 0 ? 1.5f : -1.4f) + c.id;
                    home = TerrainBuilder.Ground(p2.x + Mathf.Cos(ang) * r, p2.z + Mathf.Sin(ang) * r);
                }
            }

            // ---- a scene holds them where it began; afterwards they hurry to where they should be by now
            bool acting = Acting;
            float hop = 0;
            if (acting && simSpeed > 2000) { _beats.Clear(); acting = false; }   // no time for theatre at these speeds
            if (acting)
            {
                if (_knock.sqrMagnitude > 0.01f)
                {
                    var on = _scenePos + _knock * step;
                    if (Wall(on)) _knock = Vector3.zero; else { _scenePos = on; _knock *= Mathf.Exp(-KnockFades * step); }
                }
                _offset = _scenePos - home;
            }
            else if (_offset.sqrMagnitude > 1e-4f)
            {
                float d = _offset.magnitude;
                _offset = d > 30f || simSpeed > 2000 ? Vector3.zero : _offset * (Mathf.Max(0, d - dt * pace * Mathf.Max(3.2f, d * 0.9f)) / d);
            }
            var pos = home + _offset;
            if (_offset.sqrMagnitude > 0.01f) pos.y = TerrainBuilder.Floor(pos.x, pos.z);

            var vel = _hasLast && dt > 1e-5f ? (pos - _lastPos) / dt : Vector3.zero;
            _lastPos = pos; _hasLast = true;
            float speed = new Vector2(vel.x, vel.z).magnitude;
            if (speed > 160f) speed = 0;   // moved to another moment in time, not running
            float size = _size * _display;
            bool moving = !acting && speed > 0.12f && !ploughing && simSpeed > 0;
            Going = moving ? vel : Vector3.zero;

            // ---- which movement, and how far through it
            string wanted; float rate = 1f; People.Clip clip;
            if (acting)
            {
                _beatTime += step;
                while (_beats.Count > 0 && _beatTime >= _beats[0].secs) { _beatTime -= _beats[0].secs; _beats.RemoveAt(0); }
            }
            if (_beats.Count > 0)
            {
                var b = _beats[0];
                float k = Mathf.Clamp01(_beatTime / b.secs);
                float u = b.loop ? Mathf.Repeat(_beatTime / b.clip.Seconds, 1f) : Mathf.Repeat(Mathf.Lerp(b.from, b.to, k), 1.0001f);
                if (b.hop > 0) hop = 4f * k * (1 - k) * b.hop;
                Play(b.clip, u, b.hop > 0 || b.clip == _clip ? 0.06f : 0.16f, step);
            }
            else
            {
                bool carry = false;
                bool dancing = moving && w.IsDancing(c);
                if (dancing)
                {
                    // in a long line through the village, hopping from one foot to the other
                    wanted = "walk_happy"; clip = Clip(wanted);
                    rate = Mathf.Min(speed / size / clip.Speed, 2.2f);
                    hop = Mathf.Abs(Mathf.Sin(_clock * 6.5f + c.id)) * 0.32f;
                }
                else if (moving)
                {
                    bool loaded = LoadFor(c, act, t, farmer) is Mesh m && m && (m == _sheaf || _loadInArms);
                    float perSecond = speed / size;   // in the body's own metres
                    if (perSecond < 2.7f)
                    {
                        carry = loaded;
                        wanted = c.injuredUntilDay >= SimTime.DayIndex((long)t) ? "walk_hurt" : loaded ? "walk_carry" : age >= 66 ? "walk_old"
                            : age < 14 || c.mood > 0.82f ? "walk_happy" : "walk";
                    }
                    else wanted = perSecond < 6f ? "jog" : "run";
                    clip = Clip(wanted);
                    rate = Mathf.Min(perSecond / clip.Speed, 1.9f);
                }
                else { wanted = Doing(w, c, t, ploughing); clip = Clip(wanted); if (ploughing) rate = 0.9f; }
                float u;
                if (clip != _clip) u = clip.Loop && !moving ? Hash(c.id, 11) : 0;
                else { u = _u + (moving ? dt * (simSpeed > 0 ? 1 : 0) : step) * rate / clip.Seconds; u = clip.Loop ? Mathf.Repeat(u, 1f) : Mathf.Min(u, 1f); }
                float was = _u;
                Play(clip, u, moving ? 0.14f : 0.3f, step);
                // a puff of dust at each footfall, near the camera and at watchable speeds
                if (moving && StepDust && simSpeed <= 700 && (Mathf.Floor(was * 2) != Mathf.Floor(u * 2)) && (pos - CameraPos).sqrMagnitude < 55 * 55)
                { StepDust.transform.position = pos + Vector3.up * 0.05f; StepDust.Emit(1); }
                _lastStep = carry ? 1 : 0;
            }

            // ---- which way they face
            float yaw = _yaw;
            if (moving) yaw = Mathf.Atan2(vel.x, vel.z) * Mathf.Rad2Deg + (hop > 0 ? Mathf.Sin(_clock * 3.25f + c.id) * 40f : 0);
            else if (ploughing && speed > 0.05f) yaw = Mathf.Atan2(vel.x, vel.z) * Mathf.Rad2Deg;
            else
            {
                _faceTimer -= dt;
                if (_faceTimer <= 0) { _faceTimer = 0.5f + Hash(c.id, 3) * 0.3f; _face = LookingAt(w, c, kind); }
                if (_face.HasValue)
                {
                    var d = _face.Value - pos;
                    if (d.x * d.x + d.z * d.z > 0.04f) yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
                }
            }
            _yaw = Mathf.LerpAngle(_yaw, yaw, 1 - Mathf.Exp(-dt * (moving ? 10 : 6)));

            // ---- size: a little larger than life, and larger still from high up
            float cam = Vector3.Distance(pos, CameraPos);
            _display = Mathf.Lerp(_display, Chunk(cam), 1 - Mathf.Exp(-dt * 6f));
            size = _size * _display;
            transform.localScale = Vector3.one * _display;
            transform.position = pos + Vector3.up * hop;
            transform.rotation = Quaternion.Euler(0, _yaw, 0);

            _flash = Mathf.Max(0, _flash - dt * 1.4f);
            Draw(w, c, act, t, cam, size, farmer, ploughing, moving);
        }

        /// <summary>Someone to talk to, a fire to fight, the anvil, the river.</summary>
        Vector3? LookingAt(World w, Citizen c, ActivityKind kind)
        {
            var me = w.PositionNow(c);
            switch (kind)
            {
                case ActivityKind.Socialize:
                case ActivityKind.Trade:
                case ActivityKind.Idle:
                case ActivityKind.Distracted:
                case ActivityKind.Festival:
                {
                    if (kind == ActivityKind.Distracted)
                        foreach (var g in w.Glimmers) if (g.until > w.Time && Vec2.Distance(g.pos, me) < 14f && Vec2.Distance(g.pos, me) > 0.3f) return TerrainBuilder.Ground(g.pos);
                    Citizen near = null; float best = kind == ActivityKind.Festival ? 9f : 4.5f;
                    foreach (var o in w.Citizens)
                    {
                        if (o.id == c.id || o.activity == null || !o.IsActive || o.activity.kind == ActivityKind.Travel || o.activity.kind == ActivityKind.Sleep || w.IsIndoors(o)) continue;
                        float d = Vec2.Distance(w.PositionNow(o), me);
                        if (d < best && d > 0.15f) { best = d; near = o; }
                    }
                    return near != null ? TerrainBuilder.Ground(w.PositionNow(near)) : (Vector3?)null;
                }
                case ActivityKind.FightFire:
                    foreach (var f in w.Fires) if (f.active && Vec2.Distance(f.pos, me) < 14f) return TerrainBuilder.Ground(f.pos);
                    return null;
                case ActivityKind.Build:
                case ActivityKind.Work:
                {
                    if (c.occupation == Occupation.Fisher) return TerrainBuilder.Ground(VillageLayout.RiverX(me.z), me.z);
                    Building at = null; float best = 11f;
                    foreach (var b in w.Buildings)
                    {
                        if (b.destroyed && b.buildProgress <= 0) continue;
                        float d = Vec2.Distance(b.pos, me);
                        if (d < best) { best = d; at = b; }
                    }
                    return at != null ? TerrainBuilder.Ground(at.pos) : (Vector3?)null;
                }
            }
            return null;
        }

        void Play(People.Clip clip, float u, float blend, float step)
        {
            if (clip != _clip)
            {
                if (_clip != null) { _before = _clip; _uBefore = _u; _mix = 1; _mixTime = Mathf.Max(0.02f, blend); }
                _clip = clip;
            }
            _u = u;
            if (_mix > 0) _mix = Mathf.Max(0, _mix - step / _mixTime);
        }

        /// <summary>What they have with them on the road.</summary>
        Mesh LoadFor(Citizen c, Activity act, double t, bool farmer)
        {
            if (_age < 14 || act.kind != ActivityKind.Travel) return null;
            // home from the fields with a sheaf in harvest time
            if (farmer && SimTime.IsHarvest((long)t) && act.path != null && act.path.Count > 0 && act.path[0].z < -40f) return _sheaf;
            bool loaded = c.cargoItem != ItemType.None || c.occupation == Occupation.Woodcutter || c.occupation == Occupation.Merchant || (c.id + SimTime.DayIndex((long)t)) % 3 != 0;
            return loaded ? _load : null;
        }

        void Draw(World w, Citizen c, Activity act, double t, float cam, float size, bool farmer, bool ploughing, bool moving)
        {
            if (Crowd == null || _clip == null) return;
            bool near = cam < DetailDistance;
            var at = Matrix4x4.TRS(transform.position, transform.rotation, Vector3.one * size);
            float mix = _before != null ? _mix * _mix * (3 - 2 * _mix) : 0;
            var a = new Vector4(_clip.At(_u), _before != null ? _before.At(_uBefore) : 0, mix, People.Column(_rig));
            var b = _dyes;
            var k = new Vector4(_accent, _shoes, _head, _flash);
            Crowd.Person();
            Crowd.Add(near ? _body : _bodyFar, at, a, b, k, true);
            bool detail = cam < DetailDistance * 3.2f, hatless = Time.time < _hatUntil;
            for (int i = hatless && _hasHat ? 1 : 0; i < (detail ? _worn.Count : Mathf.Min(1, _worn.Count)); i++) Crowd.Add(_worn[i], at, a, b, k, detail && near);
            if (hatless && Herd != null)
            {
                float hop = Mathf.Abs(Mathf.Sin(_clock * 4.6f));
                var ahead = transform.position + transform.forward * (1.5f + 0.5f * Mathf.Sin(_clock * 2.3f)) * size + transform.right * Mathf.Sin(_clock * 3.1f) * 0.5f;
                Herd.Thing(Beast.Hat, TerrainBuilder.Ground(ahead.x, ahead.z) + Vector3.up * (0.12f + hop * 0.75f), Quaternion.Euler(hop * 40f, _clock * 260f, 18f), 1.25f * size, Color.white);
            }
            if (Time.time < _melonUntil && Herd != null)
                Herd.Thing(Beast.MelonHalf, HeadPosition + transform.up * (0.02f * size), transform.rotation * Quaternion.Euler(172f, 0, 8f), 0.85f * size, Color.white);
            if (Time.time < _beesUntil) Mayhem.Swarm(HeadPosition - Vector3.up * 0.15f, 5, 0.55f * size, 0.30f * size, 1f);
            if (Time.time < _frogUntil) Crowd.Add(_frog, at, a, b, k, false);
            if (Time.time < _sheetUntil) Crowd.Add(_sheet, at, a, b, k, true);

            if (detail && !Acting)
            {
                double h = SimTime.HourOfDay(t);
                var load = LoadFor(c, act, t, farmer);
                if (ploughing) Crowd.Add(_plough, at, a, b, k, near);
                else if (load) Crowd.Add(load, at, a, b, k, near);
                else if (farmer && act.kind == ActivityKind.Work && SimTime.IsHarvest((long)t) && act.nodeId == w.Nav["Barn"] && t - act.start < 0.45 * (act.end - act.start)) Crowd.Add(_sheaf, at, a, b, k, near);
                else if (_clip.Name == "bucket") Crowd.Add(_bucket, at, a, b, k, near);
                else if (_tool && (_toolWalks || _toolClips.Contains(_clip.Name))) Crowd.Add(_tool, at, a, b, k, near);
                else if (moving && _lantern && (h >= 19.5 || h < 5.5)) Crowd.Add(_lantern, at, a, b, k, false);
            }

            if (Sprites == null) return;
            if (BlobShadows && cam < 170f) Sprites.Shadow(TerrainBuilder.Ground(transform.position.x, transform.position.z), 0.42f * size, 0.42f);
            _feelTime += Time.unscaledDeltaTime;
            if (_feelTime < _feelFor)
            {
                float u = _feelTime / _feelFor;
                float pop = Mathf.Min(1, _feelTime * 6f); pop = pop < 1 ? pop * (2.4f - 1.4f * pop) : 1;
                float fade = Mathf.Clamp01((1 - u) * 5f);
                float s = (0.75f + 0.012f * cam) * pop;
                bool spin = _feeling == Feeling.Dizzy;
                float lift = _clip.Name.StartsWith("fall") || _clip.Name == "get_up" ? 0.75f : 1f;
                Sprites.Picture(transform.position + Vector3.up * (Height * lift + 0.35f + s * 0.45f + Mathf.Sin(_feelTime * 3f) * 0.06f), s, _feeling, fade, CameraFacing, spin ? Mathf.Sin(_feelTime * 5f) * 14f : Mathf.Sin(_feelTime * 2.4f) * 6f);
            }
        }
    }
}
