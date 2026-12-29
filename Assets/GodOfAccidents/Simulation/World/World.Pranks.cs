using System;
using System.Collections.Generic;

namespace GOA.Sim
{
    /// <summary>How something that happened looked, so the view can act it out. (Append only: it is saved.)</summary>
    public enum Look { None, Fall, Fly, Bonk, Butt, Slip, Frog, Sheet, Bees, Laugh, Dance, Scramble, Wonder, Quarrel, Panic, Bell, Help, Bowled, Splat }

    public enum RunnerKind { Barrel, Goat, Pig, Sheep }

    /// <summary>Something on the loose: it follows a path and bowls over whoever is in the way.</summary>
    public class Runner
    {
        public int id; public RunnerKind kind; public List<Vec2> path = new List<Vec2>(); public float length, speed;
        public long start, end; public int causeEventId = -1; public bool done;
        public List<int> hit = new List<int>();
        // animals make up their minds as they go: the corners still ahead, who they are after, and how many more they have in them
        public List<Vec2> ahead = new List<Vec2>(); public int aim = -1, left;
    }

    public enum HappeningKind { Frogs, Coins, Dance, Slippery, Bees, Star }

    /// <summary>A patch of ground where something odd is going on for a while.</summary>
    public class Happening
    {
        public int id; public HappeningKind kind; public Vec2 pos; public float radius; public long start, until; public int causeEventId = -1;
        public List<int> hit = new List<int>();
    }

    /// <summary>
    /// The mischief: toys set around the village for the player to nudge, things on the loose, people falling over one
    /// another, and the big miracles. Everything that knocks someone down goes through Tumble, so every prank gets the
    /// same dominoes, laughter and quarrels. All of it belongs to rules 2: worlds begun before it existed keep living by
    /// rules 1 until they are upgraded by a recorded input, so their past can still be lived again exactly.
    /// </summary>
    public sealed partial class World
    {
        public const int LatestRules = 2;
        /// <summary>Which edition of the rules this world lives by (see above). Only ever test it with ">=".</summary>
        public int Rules { get; private set; } = 1;
        /// <summary>Old enough for courting, dice and other grown-up business (worlds of rules 1 said sixteen).</summary>
        public const int GrownUp = 18;
        bool IsGrownUp(Citizen c) => c.AgeYears(Time) >= (Rules >= 2 ? GrownUp : 16);
        /// <summary>Toys, dominoes and miracles are on. A challenge is a puzzle, and keeps the odds it was designed with.</summary>
        public bool Mischief => Rules >= 2 && !Scenario.isChallenge;

        public readonly List<Runner> Runners = new List<Runner>();
        public readonly List<Happening> Happenings = new List<Happening>();
        int _nextMischief;
        readonly Dictionary<int, long> _downUntil = new Dictionary<int, long>();   // who is on the ground, until when
        readonly Dictionary<int, int> _toppled = new Dictionary<int, int>();       // how many went down, by the prank that did it
        readonly Dictionary<int, float> _refunds = new Dictionary<int, float>();   // energy already given back, by the act that earned it
        long _nextAftermath;

        // what a directive is for, when it is not a building's fire (those use the fire's id) or a Beckon (-2, -3)
        const int RunTag = -4, GatherTag = -5, DanceTag = -6;

        public static bool IsToy(PropType t) => t >= PropType.Beehive && t <= PropType.ShopSign;
        public static bool IsMiracle(PowerType p) => p >= PowerType.FrogRain;

        void AddToys()
        {
            if (Mischief) foreach (var d in VillageLayout.Toys) AddProp(d.type, d.pos, true, d.label);
        }

        void UpgradeTo(int rules)
        {
            if (rules <= Rules) return;
            Rules = rules;
            AddToys();
        }

        /// <summary>
        /// A chain gives energy back, but an act never earns more than it cost: a good prank is free, a miss is not.
        /// </summary>
        float Refund(SimEvent e)
        {
            if (!Mischief) return Scenario.chainEnergy;
            int root = e.roots[e.roots.Length - 1];
            _refunds.TryGetValue(root, out float given);
            float give = Math.Min(Scenario.chainEnergy, CostOf(Ledger.Get(root).power) - given);
            if (give <= 0) return 0;
            _refunds[root] = given + give;
            return give;
        }

        // ------------------------------------------------------------------ going down

        public bool IsDown(Citizen c) => _downUntil.TryGetValue(c.id, out long until) && until > Time;

        bool CanFall(Citizen c) => IsAwakeOutside(c) && c.activity.kind != ActivityKind.FightFire && !IsDown(c) && c.AgeYears(Time) >= 5;

        /// <summary>Everyone awake and outdoors near a spot, nearest first.</summary>
        List<Citizen> Within(Vec2 at, float radius, Func<Citizen, bool> ok = null)
        {
            var list = new List<Citizen>();
            foreach (var c in Citizens)
                if (IsAwakeOutside(c) && c.activity.kind != ActivityKind.FightFire && Vec2.Distance(PositionNow(c), at) <= radius && (ok == null || ok(c))) list.Add(c);
            // ids settle ties, so the order never depends on anything but the world
            list.Sort((a, b) =>
            {
                int k = Vec2.Distance(PositionNow(a), at).CompareTo(Vec2.Distance(PositionNow(b), at));
                return k != 0 ? k : a.id.CompareTo(b.id);
            });
            return list;
        }

        /// <summary>A place in the open to belong to while standing at a spot (never a door or a hall: people there are indoors).</summary>
        int OpenNode(Vec2 at) => Nav.Nearest(at, n => n.kind != NodeKind.Door && n.kind != NodeKind.Edge && !VillageLayout.IndoorNodes.Contains(n.name));

        /// <summary>Somebody goes down. The one place it happens, whatever did it: dominoes and onlookers follow from here.</summary>
        SimEvent Tumble(Citizen c, int cause, Look look, string title, string detail, int depth = 0, SimEventType type = SimEventType.Tumble)
        {
            var here = PositionNow(c);
            var e = Record(type, title, detail, depth == 0 ? 2 : 1, C(cause), C(c.id), here, false, look);
            bool flew = look == Look.Fly || look == Look.Butt || look == Look.Bowled;
            long down = (flew ? 13 : 11) * SimTime.Minute;
            _downUntil[c.id] = Time + down;
            Remember(c, look == Look.Bonk ? "Was hit on the head out of a clear sky" : look == Look.Splat ? "Was hit in the face by a melon" : look == Look.Fly || look == Look.Bowled ? "Was sent flying" : "Fell flat in front of everyone", e.id);
            if (c.cargoItem != ItemType.None) SpillCargo(c, e.id, here);
            Interrupt(c, ActivityKind.Idle, down, e.id);
            if (depth < 4) Schedule(Time + 24, TaskKind.Domino, c.id, e.id, depth);
            if (e.roots.Length > 0) Schedule(Time + 3 * SimTime.Minute, TaskKind.Aftermath, c.id, e.id, depth);
            return e;
        }

        void SpillCargo(Citizen c, int cause, Vec2 here)
        {
            var item = c.cargoItem;
            c.cargoItem = ItemType.None;
            var drop = here + Vec2.FromAngle(Rand.RangeF(0, 6.283f, Seed, c.id, Time, 0, (int)Salt.Trip + 1)) * 1.8f;
            var dropped = Record(SimEventType.ItemDropped, $"A {ItemName(item)} rolls into the grass", $"Nobody notices the {ItemName(item)} that tumbled from {c.Name}'s pack.", 1, C(cause), C(c.id), drop);
            SpawnGroundItem(item, drop, dropped.id);
        }

        /// <summary>Whoever stands too close to someone falling goes down with them.</summary>
        void Domino(int cid, int cause, int depth)
        {
            var c = Citizens[cid];
            var here = PositionNow(c);
            int fell = 0;
            foreach (var o in Within(here, 2.4f, x => x.id != cid && CanFall(x)))
            {
                if (!Rand.Chance(0.82, Seed, o.id, Time, cid, (int)Salt.Domino)) continue;
                var e = Tumble(o, cause, Look.Fall, Words(o.id, $"{o.Name} goes down too", $"{c.firstName} takes {o.Name} along", $"{o.Name} trips over {c.firstName}", $"{c.firstName} clutches at {o.Name}. Both go"),
                    Words(o.id + 1, "It is getting crowded down there.", "Arms, legs, and somebody's hat.", "An apology is begun and not finished."), depth + 1);
                CountToppled(PrankOf(e), e);
                if (++fell >= 2) break;
            }
        }

        /// <summary>Someone fell over in public. People laugh, or help, or it turns into a quarrel, and so it goes on.</summary>
        void Aftermath(int cid, int cause, int depth)
        {
            if (Time < _nextAftermath) return;   // one scene at a time
            var c = Citizens[cid];
            if (!IsAwakeOutside(c)) return;
            var here = PositionNow(c);
            var near = Within(here, 11f, o => o.id != cid && !IsDown(o) && !o.offMapResident && o.AgeYears(Time) >= 5 && o.activity.kind != ActivityKind.Flee);
            if (near.Count == 0) return;
            _nextAftermath = Time + 100;
            var w = near[0];
            double r = Rand.U01(Seed, cid, Time, w.id, (int)Salt.Prank);
            if (r < (w.Has(Trait.Kind) ? 0.6 : 0.22) && !c.offMapResident)
            {
                Meet(w, c, cause, "helps up", false);
                return;
            }
            var actors = new List<int>();
            foreach (var o in near) { if (actors.Count >= 4) break; actors.Add(o.id); o.mood = Math.Min(1f, o.mood + 0.05f); }
            int many = actors.Count;
            actors.Add(cid);
            var laugh = Record(SimEventType.Laughter, many == 1 ? $"{w.Name} laughs at {c.firstName}" : Words(cid, $"{Count(many)} villagers laugh at {c.firstName}", $"{w.firstName} and others are in stitches", $"Nobody will let {c.firstName} forget this"),
                Words(cid + 1, "It is not kind, but it is funny.", "Somebody has to sit down.", "It will be told again at the Crooked Kettle."), 1, C(cause), actors.ToArray(), here, false, Look.Laugh);
            // some people cannot bear to be laughed at
            double temper = c.Has(Trait.Reckless) || c.Has(Trait.Greedy) || c.Has(Trait.Ambitious) ? 0.6 : 0.28;
            if (c.offMapResident || w.AgeYears(Time) < 14 || c.AgeYears(Time) < 14 || AreFamily(c, w) || !Rand.Chance(temper, Seed, cid, Time, w.id, (int)Salt.Prank + 1)) return;
            var q = Record(SimEventType.Quarrel, Words(cid + 2, $"{c.Name} gives {w.Name} a shove", $"{c.firstName} squares up to {w.firstName}", $"\"Funny, is it?\" says {c.Name}"), $"{w.firstName} was laughing the loudest.", 2, C(laugh.id), C(c.id, w.id), here, false, Look.Quarrel);
            AdjustAffinity(c, w, -18, q.id);
            if (CanFall(w) && Rand.Chance(0.55, Seed, w.id, Time, cid, (int)Salt.Prank + 2))
                Tumble(w, q.id, Look.Fall, $"{w.Name} sits down in the mud", "Rather suddenly.", Math.Max(1, depth));
        }

        static string Count(int n) => n switch { 1 => "One", 2 => "Two", 3 => "Three", 4 => "Four", 5 => "Five", 6 => "Six", 7 => "Seven", 8 => "Eight", 9 => "Nine", 10 => "Ten", _ => n.ToString() };

        /// <summary>The act (yours, or fate's) that this event goes back to: everyone who falls because of it counts together.</summary>
        int PrankOf(SimEvent e)
        {
            if (e.roots.Length > 0) return e.roots[e.roots.Length - 1];
            while (e.causes.Length > 0) e = Ledger.Get(e.causes[0]);
            return e.id;
        }

        /// <summary>One more down because of this prank: three make a strike.</summary>
        void CountToppled(int prank, SimEvent last)
        {
            _toppled.TryGetValue(prank, out int n);
            _toppled[prank] = ++n;
            if (n == 3) Record(SimEventType.Strike, "Strike!", "Three villagers in one go. Somewhere, a god is keeping score.", 3, C(last.id), null, last.pos);
            else if (n == 7) Record(SimEventType.Strike, "A clean sweep!", "Seven down. The lane looks like a battlefield, if battles were sillier.", 3, C(last.id), null, last.pos);
        }

        /// <summary>
        /// Whoever is standing within a pebble's reach (at work, at the stall, in a chat), and best of all in company: they
        /// go down together. Null when there is nobody.
        /// </summary>
        Citizen StandingNear(Vec2 at, float within)
        {
            Citizen best = null; int company = -1;
            foreach (var c in Within(at, within, x => CanFall(x) && x.activity.kind != ActivityKind.Travel))   // the nearest first
            {
                var here = PositionNow(c);
                if (VillageLayout.DistanceToRiver(here) < VillageLayout.RiverHalfWidth) continue;
                int n = 0;
                foreach (var o in Citizens) if (o.id != c.id && CanFall(o) && Vec2.Distance(PositionNow(o), here) <= 2.4f) n++;
                if (n > company) { company = n; best = c; }
            }
            return best;
        }

        /// <summary>The player's own pebble does its job; one that was always lying there mostly gets stepped over.</summary>
        void TripOnPebble(Citizen c, Prop pebble)
        {
            int cause = pebble.causeEventId;
            if (cause < 0 && pebble.state != LeftThere)
            {
                if (Rand.Chance(c.cargoItem != ItemType.None ? 0.4 : 0.12, Seed, c.id, Time, pebble.id, (int)Salt.Trip)) Interrupt(c, ActivityKind.Idle, 4 * SimTime.Minute, -1);
                return;
            }
            if (!CanFall(c)) return;
            // They get up right beside it. Without this the next step was the next fall, and so on until the evening. (Histories
            // from before there were hands go the way they always went.)
            if (cause >= 0 && pebble.placedTime > 0 && HasFound(c, cause)) return;
            int age = c.AgeYears(Time);
            if (!Rand.Chance(age < 14 ? 0.75 : c.Has(Trait.Clumsy) ? 1 : 0.94, Seed, c.id, Time, pebble.id, (int)Salt.Trip)) return;
            if (cause < 0) { cause = PushOf(pebble, pebble.pos); pebble.state = 0; }   // it was only lying in wait until now
            bool carrying = c.cargoItem != ItemType.None;
            var e = Tumble(c, cause, Look.Fall, carrying ? $"{c.Name} trips and spills the cargo" : Words(c.id, $"{c.Name} trips over a pebble", $"{c.Name} finds the pebble", $"A very small stone defeats {c.Name}", $"{c.Name} goes flat on their face"),
                carrying ? $"One small pebble, and the {c.cargo} goes flying." : Words(c.id + 1, "It is a perfectly ordinary pebble.", "They look back at it as if it had done it on purpose.", "One shoe stays where it was."), 0, SimEventType.Trip);
            CountToppled(PrankOf(e), e);
            if (age > 60 && Rand.Chance(0.15, Seed, c.id, Time, 0, (int)Salt.Hit))
            {
                c.injuredUntilDay = (int)SimTime.DayIndex(Time) + 2;
                Remember(c, "Twisted an ankle on the road", Record(SimEventType.Injury, $"{c.Name} twists an ankle", $"{c.Name} will be laid up for a couple of days.", 1, C(e.id), C(c.id), PositionNow(c)).id);
            }
        }

        /// <summary>For this long somebody who has found a pebble with their foot looks where they are going.</summary>
        const long Careful = 5 * SimTime.Hour;

        /// <summary>Whether this push of a pebble has already brought them down.</summary>
        bool HasFound(Citizen c, int push)
        {
            for (int i = Ledger.Count - 1; i >= 0; i--)
            {
                var e = Ledger.Get(i);
                if (e.time < Time - Careful) return false;
                if (e.type == SimEventType.Trip && e.causes.Length > 0 && e.causes[0] == push && Array.IndexOf(e.actors, c.id) >= 0) return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ running about

        /// <summary>The place to run to: far from what frightened them, not too far from where they stand.</summary>
        int AwayNode(Citizen c, Vec2 from)
        {
            var here = PositionNow(c);
            int best = Nav["Well"]; float score = float.MinValue;
            foreach (var n in Nav.nodes)
            {
                if (n.kind == NodeKind.Door || n.kind == NodeKind.Edge || VillageLayout.IndoorNodes.Contains(n.name)) continue;
                float d = Vec2.Distance(n.pos, here);
                if (d > 34f || d < 6f || !SameBank(n.pos, here)) continue;
                float s = Vec2.Distance(n.pos, from) - d * 0.35f;
                if (s > score) { score = s; best = n.id; }
            }
            return best;
        }

        /// <summary>On the same side of the river (people in a hurry do not look for the bridge).</summary>
        static bool SameBank(Vec2 a, Vec2 b) => (a.x > VillageLayout.RiverX(a.z)) == (b.x > VillageLayout.RiverX(b.z));

        void RunFrom(Citizen c, Vec2 from, int cause, int minutes, string to = null)
        {
            int node = to != null && SameBank(PositionNow(c), Nav.Node(Nav[to]).pos) ? Nav[to] : AwayNode(c, from);
            var spot = Nav.Node(node).pos + Vec2.FromAngle(Rand.RangeF(0, 6.283f, Seed, c.id, Time, node, (int)Salt.Prank)) * 2.6f;
            SetDirective(c, ActivityKind.Flee, node, spot, Time + minutes * SimTime.Minute, cause, RunTag, 2.7f);
        }

        /// <summary>Called to a spot in the open, to stand (or dance, or grab) somewhere around it.</summary>
        void Gather(Citizen c, ActivityKind kind, Vec2 around, float ring, int cause, int minutes, float haste)
        {
            if (!SameBank(PositionNow(c), around)) return;
            var spot = around + Vec2.FromAngle(Rand.RangeF(0, 6.283f, Seed, c.id, Time, 5, (int)Salt.Prank)) * (ring * (0.45f + 0.55f * (float)Rand.U01(Seed, c.id, Time, 6, (int)Salt.Prank)));
            SetDirective(c, kind, OpenNode(around), spot, Time + minutes * SimTime.Minute, cause, GatherTag, haste);
        }

        /// <summary>People who run without looking run into people who are looking the other way.</summary>
        void Collide(int cid, int cause, int tries)
        {
            var c = Citizens[cid];
            var d = DirectiveOf(c);
            if (!c.IsActive || d == null || d.haste < 2f || tries > 16) return;
            if (!IsDown(c) && c.activity.kind == ActivityKind.Travel)
                foreach (var o in Within(PositionNow(c), 1.9f, x => x.id != cid && CanFall(x) && (DirectiveOf(x)?.kind ?? ActivityKind.Idle) != ActivityKind.Flee))
                {
                    if (!Rand.Chance(0.75, Seed, o.id, Time, cid, (int)Salt.Hit)) continue;
                    var e = Tumble(o, cause, Look.Fall, Words(o.id, $"{c.firstName} runs straight into {o.Name}", $"{o.Name} is flattened by {c.firstName}", $"{o.Name} was only standing there"), Words(o.id + 1, "There was no time to explain.", "Nobody stops to apologise.", "It was that sort of day."));
                    CountToppled(PrankOf(e), e);
                    return;   // once is enough for one runner
                }
            Schedule(Time + 25, TaskKind.Collide, cid, cause, tries + 1);
        }

        // ------------------------------------------------------------------ things on the loose

        const float BarrelSpeed = 0.036f, GoatSpeed = 0.044f;

        /// <summary>
        /// Where somebody will be at a time not far off, going by what they are doing now. False if they will be indoors by
        /// then, or if there is no telling (what they are doing ends more than `slack` seconds before that).
        /// </summary>
        bool Foresee(Citizen c, double t, double slack, out Vec2 at)
        {
            var a = c.activity;
            at = PositionAt(c, t);
            if (t <= a.end) return true;
            if (a.kind == ActivityKind.Travel && a.nodeId >= 0)
            {
                var n = Nav.Node(a.nodeId);
                if (n.kind == NodeKind.Door || n.kind == NodeKind.Edge || VillageLayout.IndoorNodes.Contains(n.name)) return false;
                slack += 5 * SimTime.Minute;   // they will be doing something there for a while
            }
            return t <= a.end + slack;
        }

        /// <summary>Everyone who could be bowled over and is somewhere near a route.</summary>
        List<Citizen> Along(Vec2[] route, float within)
        {
            var list = new List<Citizen>();
            foreach (var c in Citizens) if (CanFall(c) && NearPath(PositionNow(c), route, within)) list.Add(c);
            return list;
        }

        /// <summary>
        /// The way a barrel goes: down its run, but it always finds people's legs. It bends towards whoever will be close by
        /// when it gets there, so the number over the stack is the number that goes down.
        /// </summary>
        List<Vec2> BarrelPath(Vec2[] run, double start, HashSet<int> taken)
        {
            const float Swerve = 3.4f; const int Most = 4;
            float total = NavGraph.Length(new List<Vec2>(run)), gone = 0;
            double lasts = total / BarrelSpeed;
            // the time it passes a distance: the easing of RunnerDistance, the other way round
            double When(float d) { double f = Math.Min(1, d / total); return start + lasts * (1.55 - Math.Sqrt(1.55 * 1.55 - 2.2 * f)) / 1.1; }
            var path = new List<Vec2> { run[0] };
            var people = Along(run, 14f);
            int found = 0;
            for (int i = 0; i + 1 < run.Length;)
            {
                var from = path[path.Count - 1]; var to = run[i + 1];
                Citizen best = null; Vec2 where = to; float nearest = float.MaxValue;
                if (found < Most)
                    foreach (var c in people)
                    {
                        if (taken.Contains(c.id)) continue;
                        var at = PositionNow(c); bool there = true;
                        for (int k = 0; k < 2 && there; k++) there = Foresee(c, When(gone + Vec2.Distance(from, at)), SimTime.Minute, out at);
                        float d = Vec2.Distance(from, at);
                        if (!there || d >= nearest || d < 0.4f || Vec2.DistanceToSegment(at, from, to, out float u) > Swerve || u <= 0.02f || Blocked(from, at)) continue;
                        nearest = d; best = c; where = at;
                    }
                if (best != null) { taken.Add(best.id); found++; } else i++;
                gone += Vec2.Distance(from, where);
                path.Add(where);
            }
            return AvoidBuildings(path);
        }

        void RollBarrels(int cause)
        {
            RefreshStanding();
            var taken = new HashSet<int>();
            for (int i = 0; i < VillageLayout.BarrelRuns.Length; i++)
            {
                var r = new Runner { id = _nextMischief++, kind = RunnerKind.Barrel, start = Time + 20 + i * 45, speed = BarrelSpeed, causeEventId = cause };
                r.path = BarrelPath(VillageLayout.BarrelRuns[i], r.start, taken);
                r.length = NavGraph.Length(r.path);
                r.end = r.start + Math.Max(60, (long)(r.length / r.speed));
                Runners.Add(r);
                Schedule(r.start, TaskKind.RunnerStep, r.id);
            }
        }

        /// <summary>An animal sets off along a route, and goes after so many people on the way.</summary>
        void LetLoose(RunnerKind kind, float speed, int delay, int cause, Vec2[] route, int prey)
        {
            var r = new Runner { id = _nextMischief++, kind = kind, start = Time + delay, end = Time + delay, speed = speed, causeEventId = cause, left = prey };
            r.path.Add(route[0]);
            for (int i = 1; i < route.Length; i++) r.ahead.Add(route[i]);
            Runners.Add(r);
            Schedule(r.start, TaskKind.RunnerStep, r.id);
        }

        /// <summary>Who an animal goes after on its way to the next corner: the nearest person who will still be out there when it arrives.</summary>
        Citizen Prey(List<Citizen> people, Vec2 from, Vec2 corner, double t, float speed, Func<int, bool> spared, out Vec2 where)
        {
            Citizen best = null; where = corner;
            float nearest = float.MaxValue, straight = Vec2.Distance(from, corner);
            foreach (var c in people)
            {
                if (spared(c.id) || !CanFall(c)) continue;
                var at = PositionNow(c);
                if (Vec2.Distance(from, at) > 26f) continue;
                bool there = true;
                for (int k = 0; k < 2 && there; k++) there = Foresee(c, t + Vec2.Distance(from, at) / speed, 12 * SimTime.Minute, out at);
                float d = Vec2.Distance(from, at);
                if (!there || d >= nearest || d + Vec2.Distance(at, corner) - straight > 13f || !SameBank(from, at) || Blocked(from, at)) continue;
                nearest = d; best = c; where = at;
            }
            return best;
        }

        /// <summary>Corners it has already cut are not gone back for.</summary>
        static int NextCorner(IReadOnlyList<Vec2> route, int k, Vec2 from)
        {
            while (k + 1 < route.Count && SameBank(from, route[k + 1]) && Vec2.Distance(from, route[k + 1]) < Vec2.Distance(route[k], route[k + 1])) k++;
            return k;
        }

        /// <summary>How many people these animals would get, going by what everyone is doing now.</summary>
        int WouldCatch(Vec2[][] routes, float speed, int firstDelay, int apart, int preyEach)
        {
            RefreshStanding();
            var taken = new HashSet<int>();
            for (int i = 0; i < routes.Length; i++)
            {
                var route = routes[i]; var people = Along(route, 20f);
                var at = route[0]; double t = Time + firstDelay + i * apart; int left = preyEach;
                for (int k = 1; k < route.Length;)
                {
                    k = NextCorner(route, k, at);
                    var where = route[k];
                    var c = left > 0 ? Prey(people, at, route[k], t, speed, taken.Contains, out where) : null;
                    if (c == null) { where = route[k]; k++; } else { taken.Add(c.id); left--; }
                    t += Vec2.Distance(at, where) / speed; at = where;
                }
            }
            return taken.Count;
        }

        /// <summary>How far along its path something on the loose has got. Barrels set off with a rush and slow to a stop.</summary>
        public static float RunnerDistance(Runner r, double t)
        {
            if (r.kind != RunnerKind.Barrel) return (float)Math.Max(0, Math.Min(r.length, (t - r.start) * r.speed));
            float u = (float)Math.Max(0, Math.Min(1, (t - r.start) / Math.Max(1, r.end - r.start)));
            return u * (1.55f - 0.55f * u) * r.length;
        }

        public Vec2 RunnerPosition(Runner r, double t) => NavGraph.Sample(r.path, RunnerDistance(r, t));

        /// <summary>
        /// An animal thinks again: still after the same person (who may have moved), after somebody else, or on to the next
        /// corner. Only the part of its path that it has not run yet ever changes.
        /// </summary>
        void Steer(Runner r, Vec2 here)
        {
            var goal = here;
            if (Time > r.start + 50 * SimTime.Minute) r.left = 0;   // even a goat gets tired
            bool after = r.aim >= 0, there = Time >= r.end;
            if (after && !r.hit.Contains(r.aim))
            {
                var c = Citizens[r.aim];
                if (!there && CanFall(c) && Foresee(c, Time + Vec2.Distance(here, PositionNow(c)) / r.speed, 12 * SimTime.Minute, out goal) && SameBank(here, goal))
                {
                    if (Vec2.Distance(goal, r.path[r.path.Count - 1]) > 0.8f) Head(r, here, goal);
                    return;
                }
                r.left++;   // that one got away: somebody else will do
            }
            else if (!after && !there && (r.left == 0 || (Time / 8 + r.id) % 3 != 0)) return;   // on the way to a corner, with an eye out for people
            r.aim = -1;
            if (!after && there && r.path.Count > 1 && r.ahead.Count > 0) r.ahead.RemoveAt(0);
            if (r.ahead.Count == 0) { if (after) Head(r, here, here); return; }
            int skip = NextCorner(r.ahead, 0, here);
            var prey = r.left > 0 ? Prey(Citizens, here, r.ahead[skip], Time, r.speed, id => r.hit.Contains(id) || IsChased(r, id), out goal) : null;
            if (prey == null && !after && !there) return;   // nobody new: carry on
            r.ahead.RemoveRange(0, skip);
            if (prey != null) { r.aim = prey.id; r.left--; } else goal = r.ahead[0];
            Head(r, here, goal);
        }

        bool IsChased(Runner by, int id)
        {
            foreach (var o in Runners) if (!o.done && o != by && o.causeEventId == by.causeEventId && (o.aim == id || o.hit.Contains(id))) return true;
            return false;
        }

        /// <summary>From where it is now, turn towards a spot.</summary>
        void Head(Runner r, Vec2 here, Vec2 goal)
        {
            float gone = RunnerDistance(r, Time);
            // forget the part it has not run
            for (int i = 1; i < r.path.Count; i++)
            {
                float leg = Vec2.Distance(r.path[i - 1], r.path[i]);
                if (gone < leg) { r.path.RemoveRange(i, r.path.Count - i); break; }
                gone -= leg;
            }
            if (Vec2.Distance(r.path[r.path.Count - 1], here) > 0.01f) r.path.Add(here);
            var way = AvoidBuildings(new List<Vec2> { here, goal });
            for (int i = 1; i < way.Count; i++) r.path.Add(way[i]);
            r.length = NavGraph.Length(r.path);
            r.end = Math.Max(Time + 1, r.start + (long)Math.Ceiling(r.length / r.speed));
        }

        string MetBy(RunnerKind kind, Citizen c) => kind switch
        {
            RunnerKind.Barrel => Words(c.id, $"{c.Name} is bowled over by a barrel", $"A barrel takes {c.Name}'s legs away", $"{c.Name} rides a barrel, briefly", $"{c.Name} does not see the barrel"),
            RunnerKind.Goat => Words(c.id, $"A goat butts {c.Name} off their feet", $"{c.Name} loses an argument with a goat", $"{c.Name} is upended by a goat"),
            RunnerKind.Pig => Words(c.id, $"A pig runs between {c.Name}'s legs", $"{c.Name} rides a pig backwards", $"{c.Name} meets a pig at full speed"),
            _ => Words(c.id, $"{c.Name} vanishes under a sheep", $"A sheep goes straight over {c.Name}", $"{c.Name} is flattened by wool"),
        };

        void RunnerStep(int id)
        {
            Runner r = null;
            foreach (var x in Runners) if (x.id == id) r = x;
            if (r == null || r.done) return;
            var pos = RunnerPosition(r, Time);
            bool barrel = r.kind == RunnerKind.Barrel;
            foreach (var c in Within(pos, barrel ? 1.5f : 1.7f, x => CanFall(x) && !r.hit.Contains(x.id)))
            {
                r.hit.Add(c.id);
                if (!barrel && c.id != r.aim && !Rand.Chance(0.8, Seed, c.id, Time, id, (int)Salt.Hit)) continue;
                string title = MetBy(r.kind, c);
                var e = Tumble(c, r.causeEventId, barrel ? Look.Fly : Look.Butt, title, Words(c.id + 1, InTheAir));
                CountToppled(PrankOf(e), e);
            }
            if (!barrel) { RefreshStanding(); Steer(r, pos); }
            if (Time >= r.end) { r.done = true; return; }
            Schedule(Math.Min(r.end, Time + 8), TaskKind.RunnerStep, id);
        }

        // ------------------------------------------------------------------ the toys

        public static string ToyName(PropType t) => t switch
        {
            PropType.Beehive => "the beehive", PropType.Barrels => "the barrel stack", PropType.GoatGate => "the goat gate", PropType.ChapelBell => "the bell rope",
            PropType.Laundry => "the washing line", PropType.MelonStall => "the melon stall", _ => "the shop sign",
        };

        /// <summary>How long until somebody has put it right again, in minutes of village time.</summary>
        static int UsualRest(PropType t) => t switch
        {
            PropType.Beehive => 220, PropType.Barrels => 240, PropType.GoatGate => 300, PropType.ChapelBell => 100, PropType.Laundry => 130, PropType.MelonStall => 200, _ => 110,
        };

        /// <summary>
        /// However much of a hurry there is: by then the goats have run and are home again, the lane is dry, and even a sign that
        /// nobody has walked under is down.
        /// </summary>
        static long ShortestRest(PropType t) => t switch { PropType.GoatGate => 84 * SimTime.Minute, PropType.MelonStall => 56 * SimTime.Minute, _ => SignWaits + 5 * SimTime.Minute };
        long ToyRest(PropType t) => Math.Max(ShortestRest(t), (long)Math.Round(UsualRest(t) * SimTime.Minute * (double)Scenario.toyRest));
        /// <summary>The part of their usual time that the goats have to come home in.</summary>
        public float GoatsHurry => ToyRest(PropType.GoatGate) / (float)(UsualRest(PropType.GoatGate) * SimTime.Minute);

        SimEvent NudgeToy(Prop p)
        {
            var e = Intervention(PowerType.Nudge, $"You nudged {ToyName(p.type)}", "The smallest push. Nobody saw a thing.", p.pos);
            ToyGoes(p, e.id);
            return e;
        }

        /// <summary>Set a toy off, whatever pushed it: the player, a gust, or the ground shaking.</summary>
        void ToyGoes(Prop p, int cause)
        {
            if (!p.active || p.state != 0) return;
            p.state = 1; p.placedTime = Time; p.causeEventId = cause; PropVersion[p.id]++;
            Schedule(Time + ToyRest(p.type), TaskKind.ToyBack, p.id);
            switch (p.type)
            {
                case PropType.Barrels:
                {
                    var e = Prank(p, cause, Words(p.id, "Barrels on the loose!", "The barrel stack gives way", "Rumble, rumble, barrels!"), "The stack outside the Crooked Kettle shivers, leans, and goes.");
                    RollBarrels(e.id);
                    break;
                }
                case PropType.GoatGate:
                {
                    var e = Prank(p, cause, Words(p.id, "The goats are out!", "Somebody left the gate open", "Goats! Goats everywhere!"), "The latch lifts. Four goats look at each other. Then they run.");
                    for (int i = 0; i < Goats.Length; i++) LetLoose(RunnerKind.Goat, GoatSpeed, 30 + i * 40, e.id, Goats[i], 2);
                    break;
                }
                case PropType.ChapelBell:
                {
                    var e = Prank(p, cause, Words(p.id, "The chapel bell rings by itself", "Dong! Nobody is near the rope", "The bell tolls for no reason"), "Everyone who hears it comes to see what is the matter.", Look.Bell);
                    int n = 0, run = 0;
                    bool night = IsNight();
                    foreach (var c in Citizens)
                    {
                        if (n >= 16) break;
                        if (!c.IsActive || c.activity == null || c.offMapResident || IsDown(c) || c.AgeYears(Time) < 6) continue;
                        if (c.activity.kind == ActivityKind.OffMap || c.activity.kind == ActivityKind.FightFire || c.activity.kind == ActivityKind.Recover) continue;
                        if (Vec2.Distance(PositionNow(c), p.pos) > (IsAwakeOutside(c) ? 50f : 36f)) continue;
                        if (!IsAwakeOutside(c) && !Rand.Chance(night ? 0.75 : 0.5, Seed, c.id, Time, p.id, (int)Salt.Prank)) continue;
                        bool outside = IsAwakeOutside(c);
                        Gather(c, ActivityKind.Idle, VillageLayout.BellCrowd, 3.4f, e.id, 32, 2.3f);
                        if (outside && run < 5) { run++; Schedule(Time + 40, TaskKind.Collide, c.id, e.id, 0); }   // not everyone looks where they are going
                        n++;
                    }
                    if (n > 1) Schedule(Time + 9 * SimTime.Minute, TaskKind.PrankStep, p.id, e.id);
                    break;
                }
                case PropType.Beehive:
                {
                    var e = Prank(p, cause, Words(p.id, "The beehive topples!", "The hive takes a knock", "Bees. Very cross bees."), "The bees come out to discuss it.");
                    var near = Within(p.pos, 20f, c => !IsDown(c) && c.AgeYears(Time) >= 5);
                    AddHappening(HappeningKind.Bees, p.pos, 3f, 14, e.id);
                    for (int i = 0; i < near.Count && i < 3; i++)
                    {
                        var c = near[i];
                        var b = Record(SimEventType.Panic, BeesChase(c), Words(c.id + 1, BeeWords), i == 0 ? 2 : 1, C(e.id), C(c.id), PositionNow(c), false, Look.Bees);
                        RunFrom(c, p.pos, b.id, 12, i == 1 ? "Market" : "Well");
                        Schedule(Time + 40, TaskKind.Collide, c.id, b.id, 0);
                    }
                    break;
                }
                case PropType.Laundry:
                {
                    var e = Prank(p, cause, Words(p.id, "The washing takes off", "A bedsheet sails away", "Clean linen on the wing"), "One peg gives, then all of them.");
                    var near = Within(p.pos, 17f, CanFall);
                    if (near.Count == 0) break;
                    Ghost(p, e.id, near[0]);
                    break;
                }
                case PropType.MelonStall:
                {
                    var e = Prank(p, cause, Words(p.id, "Melons everywhere!", "The melon stall lets go", "Loose melons, all over the lane"), "They burst rather well. The lane is as slippery as a fish.");
                    AddHappening(HappeningKind.Slippery, VillageLayout.MelonPatch, 3.6f, 55, e.id);
                    break;
                }
                default:
                {
                    var e = Prank(p, cause, Words(p.id, "The shop sign hangs by a thread", "One nail left in the shop sign", "The sign creaks, and waits"), "It only needs somebody to walk underneath.");
                    Schedule(Time + 12, TaskKind.PrankStep, p.id, e.id);
                    break;
                }
            }
        }

        /// <summary>A bedsheet comes down on somebody. The others see what they expect to see.</summary>
        SimEvent Ghost(Prop p, int cause, Citizen ghost)
        {
            var gpos = PositionNow(ghost);
            var g = Record(SimEventType.Panic, Words(ghost.id, $"A bedsheet lands on {ghost.Name}", $"{ghost.Name} is swallowed by the washing", $"{ghost.Name} has become a ghost"), "Wooo, says the sheet. Or possibly: help.", 2, C(cause), C(ghost.id), gpos, false, Look.Sheet);
            Gather(ghost, ActivityKind.Idle, gpos, 3.5f, g.id, 11, 0.7f);
            var scared = new List<int>();
            foreach (var c in Within(gpos, 14f, x => x.id != ghost.id && CanFall(x))) { if (scared.Count >= 5) break; scared.Add(c.id); }
            if (scared.Count > 0)
            {
                var s = Record(SimEventType.Panic, scared.Count == 1 ? $"{Citizens[scared[0]].Name} runs from the ghost" : $"{Count(scared.Count)} villagers flee from a ghost", "It is broad daylight and it smells of soap, but nobody stops to think.", 2, C(g.id), scared.ToArray(), gpos, false, Look.Panic);
                foreach (int id in scared) { RunFrom(Citizens[id], gpos, s.id, 9); Schedule(Time + 40, TaskKind.Collide, id, s.id, 0); }
            }
            Schedule(Time + 11 * SimTime.Minute, TaskKind.PrankStep, p.id, g.id);
            return g;
        }

        const float SignReach = 1.8f;
        const long SignWaits = 25 * SimTime.Minute;
        static readonly Vec2[][] Goats = { Aside(VillageLayout.GoatRun, -1.35f), Aside(VillageLayout.GoatRun, -0.45f), Aside(VillageLayout.GoatRun, 0.45f), Aside(VillageLayout.GoatRun, 1.35f) };

        /// <summary>The loose sign waits for a head. If none comes by, it drops anyway.</summary>
        void SignHangs(Prop p, int cause)
        {
            var under = Within(p.pos, SignReach, CanFall);
            if (under.Count == 0 && Time < p.placedTime + SignWaits) { Schedule(Time + 10, TaskKind.PrankStep, p.id, cause); return; }
            p.state = 2; PropVersion[p.id]++;
            if (under.Count == 0) { Record(SimEventType.Prank, "The shop sign drops. It misses everybody", "It has been meaning to for years.", 1, C(cause), null, p.pos); return; }
            var c = under[0];
            var b = Tumble(c, cause, Look.Bonk, Words(c.id, $"Bonk! The sign lands on {c.Name}", $"{c.Name} catches the sign, with their head", $"The sign finds {c.Name}"), Words(c.id + 1, SignWords));
            CountToppled(PrankOf(b), b);
        }

        /// <summary>Somebody's way leads past a spot, within a time.</summary>
        bool WillPass(Citizen c, Vec2 at, float within, long soon)
        {
            var a = c.activity;
            if (a.kind != ActivityKind.Travel || a.path == null) return Vec2.Distance(PositionNow(c), at) < within;
            float speed = SpeedOf(c), walked = (float)((Time - a.start) * speed), d = NavGraph.FirstApproach(a.path, at, within, walked);
            return d >= 0 && (d - walked) / speed <= soon;
        }

        SimEvent Prank(Prop p, int cause, string title, string detail, Look look = Look.None)
            => Record(SimEventType.Prank, title, detail, 2, C(cause), null, p.pos, false, look);

        static Vec2[] Aside(Vec2[] path, float by)
        {
            var q = new Vec2[path.Length];
            for (int i = 0; i < path.Length; i++)
            {
                var d = (path[Math.Min(path.Length - 1, i + 1)] - path[Math.Max(0, i - 1)]).Normalized;
                q[i] = path[i] + new Vec2(-d.z, d.x) * by;
            }
            return q;
        }

        void ToyBack(int pid)
        {
            var p = Props[pid];
            if (p.state == 0) return;
            if (p.state > ByHand ? Time < p.placedTime + HandRest(p.type) : Scenario.isRush && Time < p.placedTime + ToyRest(p.type)) return;     // it has been ready early, and pushed again
            p.state = 0; p.causeEventId = -1; PropVersion[pid]++;
        }

        /// <summary>More time in a round begins like the round itself: with everything there is to push. (A sign that still hangs waits on.)</summary>
        void ToysReady()
        {
            foreach (var p in Props)
            {
                if (!IsToy(p.type) || !p.active || p.state == 0 || (p.type == PropType.ShopSign && p.state == 1)) continue;
                p.state = 0; p.causeEventId = -1; PropVersion[p.id]++;
            }
        }

        /// <summary>The second half of a prank: the crowd at the bell, the ghost unmasked.</summary>
        void PrankStep(int pid, int cause)
        {
            var p = Props[pid];
            if (p.type == PropType.ShopSign) { if (p.state == 1) SignHangs(p, cause); return; }
            if (p.type == PropType.ChapelBell)
            {
                var crowd = Within(VillageLayout.BellCrowd, 9f, c => !c.offMapResident);
                if (crowd.Count < 2) return;
                var e = Record(SimEventType.TownEvent, $"{Count(crowd.Count)} villagers gather, and nobody knows why", "\"Was it you?\" \"I thought it was you.\"", 2, C(cause), null, VillageLayout.BellCrowd);
                int met = 0;
                for (int i = 0; i + 1 < crowd.Count && met < 2; i++)
                    for (int j = i + 1; j < crowd.Count; j++)
                    {
                        var rel = crowd[i].Rel(crowd[j].id);
                        if (AreFamily(crowd[i], crowd[j]) || (rel != null && rel.affinity >= 20) || crowd[i].AgeYears(Time) < 12 || crowd[j].AgeYears(Time) < 12) continue;
                        Meet(crowd[i], crowd[j], e.id, "asks what all this is about, and ends up talking to", false);
                        met++; break;
                    }
            }
            else if (p.type == PropType.Laundry)
            {
                var g = Ledger.Get(cause);
                var ghost = g != null && g.actors.Length > 0 ? GetCitizen(g.actors[0]) : null;
                if (ghost == null || !IsAwakeOutside(ghost)) return;
                var here = PositionNow(ghost);
                var near = Within(here, 14f, o => o.id != ghost.id && !o.offMapResident);
                if (near.Count == 0) return;
                var actors = new List<int>();
                foreach (var o in near) { if (actors.Count >= 4) break; actors.Add(o.id); AdjustAffinity(ghost, o, 9, cause); }
                actors.Add(ghost.id);
                Record(SimEventType.Laughter, $"It was only {ghost.Name}", "The sheet comes off. There is a silence, and then a great deal of laughing.", 1, C(cause), actors.ToArray(), here, false, Look.Laugh);
            }
        }

        // ------------------------------------------------------------------ the older powers, with more of a punch

        /// <summary>A gust close by knocks hats and people about and sets off whatever hangs loose.</summary>
        void GustPranks(Vec2 origin, Vec2 dir, int cause)
        {
            var near = Within(origin + dir * 4f, 9f, c => CanFall(c));
            for (int i = 0; i < near.Count && i < 6; i++)
            {
                var c = near[i];
                double r = Rand.U01(Seed, c.id, Time, i, (int)Salt.Prank);
                if (r < 0.45)
                {
                    var e = Tumble(c, cause, Look.Fly, Words(c.id, $"The wind takes {c.Name} off their feet", $"{c.Name} leans on the wind. It moves", $"{c.Name} is blown over"), Words(c.id + 1, "It was a perfectly calm day a moment ago.", "Skirts, scarves and dignity all go the same way."));
                    CountToppled(PrankOf(e), e);
                }
                else if (r < 0.85)
                {
                    var e = Record(SimEventType.Panic, Words(c.id, $"{c.Name} chases their hat", $"{c.Name}'s hat has other plans", $"Off goes {c.Name}'s hat, and {c.firstName} after it"), Words(c.id + 1, "It waits until they are close, then moves on.", "The hat is winning."), 1, C(cause), C(c.id), PositionNow(c), false, Look.Panic);
                    var to = PositionNow(c) + dir * 13f;
                    if (VillageLayout.DistanceToRiver(to) < VillageLayout.RiverHalfWidth + 2f) to = PositionNow(c) + dir * 3f;
                    SetDirective(c, ActivityKind.Flee, OpenNode(to), to, Time + 7 * SimTime.Minute, e.id, RunTag, 2.5f);
                    Schedule(Time + 40, TaskKind.Collide, c.id, e.id, 0);
                }
            }
            int k = 0;
            foreach (var p in Props)
                if (IsToy(p.type) && p.type != PropType.GoatGate && p.active && p.state == 0 && Vec2.Distance(p.pos, origin + dir * 5f) < 11f) Schedule(Time + 30 + 50 * k++, TaskKind.ToyFalls, p.id, cause);
        }

        /// <summary>The crow lets go right above someone. They keep whatever hit them.</summary>
        bool CrowBonk(BirdFlight bird)
        {
            var c = GetCitizen(bird.targetId);
            if (c == null || !CanFall(c) || Vec2.Distance(PositionNow(c), bird.to) > 26f) return false;   // gone indoors: it falls where they were
            bird.to = PositionNow(c);
            var e = Tumble(c, bird.causeEventId, Look.Bonk, Words(c.id, $"A {ItemName(bird.item)} lands on {c.Name}'s head", $"Bonk! {c.Name} and a {ItemName(bird.item)}", $"The crow never misses. Ask {c.Name}"), Words(c.id + 1, "The crow looks extremely pleased.", "It does not say sorry.", "Out of a clear blue sky."));
            CountToppled(PrankOf(e), e);
            if (bird.item == ItemType.Feather) return true;
            int thing = SpawnGroundItem(bird.item, bird.to + new Vec2(0.5f, 0.3f), e.id).id;
            Schedule(Time + 11 * SimTime.Minute + 20, TaskKind.Keepsake, c.id, thing);
            return true;
        }

        /// <summary>Back on their feet, they notice what hit them.</summary>
        void Keepsake(int cid, int pid)
        {
            var c = Citizens[cid]; var p = Props[pid];
            if (p.active && IsAwakeOutside(c) && Vec2.Distance(PositionNow(c), p.pos) < 6f) PickUp(c, p);
        }

        // ------------------------------------------------------------------ patches of oddness

        Happening AddHappening(HappeningKind kind, Vec2 pos, float radius, int minutes, int cause)
        {
            var h = new Happening { id = _nextMischief++, kind = kind, pos = pos, radius = radius, start = Time, until = Time + minutes * SimTime.Minute, causeEventId = cause };
            Happenings.Add(h);
            if (kind != HappeningKind.Bees && kind != HappeningKind.Star) Schedule(Time + 15, TaskKind.HappeningStep, h.id);
            return h;
        }

        void HappeningStep(int id)
        {
            Happening h = null;
            foreach (var x in Happenings) if (x.id == id) h = x;
            if (h == null || Time >= h.until) return;
            switch (h.kind)
            {
                case HappeningKind.Slippery:
                case HappeningKind.Frogs:
                {
                    bool frogs = h.kind == HappeningKind.Frogs;
                    if (frogs && IsLed(h) && Time - h.start <= FrogsFall)
                    {
                        // the first of them are still in the air, or land just now
                        if (Time - h.start < FrogsFall) { Schedule(h.start + FrogsFall, TaskKind.HappeningStep, id); return; }
                        FrogsOn(h);
                    }
                    if (h.hit.Count < (h.radius <= SplashReach ? 3 : frogs && IsLed(h) ? MostUnderFrogs : 9))
                        foreach (var c in Within(h.pos, h.radius, x => CanFall(x) && x.activity.kind == ActivityKind.Travel && !h.hit.Contains(x.id)))
                        {
                            if (!Rand.Chance(frogs ? 0.12 : 0.55, Seed, c.id, Time, id, (int)Salt.Trip)) continue;
                            h.hit.Add(c.id);
                            if (h.causeEventId <= OwedBy) h.causeEventId = PushOf(Props[OwedBy - h.causeEventId], h.pos);   // so that is what it was for
                            var e = Tumble(c, h.causeEventId, Look.Slip, frogs ? Words(c.id, $"{c.Name} slips on a frog", $"{c.Name} and a frog part company") : Words(c.id, $"{c.Name} slips on a melon", $"Whoops! {c.Name} finds the melons", $"{c.Name} skates, for the first time"),
                                Words(c.id + 1, "One foot goes to market, the other stays home.", "Gravity is not on their side today.", "It is a long way down."));
                            CountToppled(PrankOf(e), e);
                        }
                    Schedule(Time + 15, TaskKind.HappeningStep, id);
                    break;
                }
                case HappeningKind.Coins:
                {
                    // the scramble: everyone gets something, not everyone gets it politely
                    if (Time - h.start < 6 * SimTime.Minute) { Schedule(h.start + 6 * SimTime.Minute, TaskKind.HappeningStep, id); return; }
                    var crowd = Within(h.pos, 6.5f, c => !h.hit.Contains(c.id) && !IsDown(c));
                    foreach (var c in crowd) { h.hit.Add(c.id); c.wealth += 3 + c.id % 4; c.mood = Math.Min(1f, c.mood + 0.1f); }
                    for (int i = 0; i + 1 < crowd.Count && i < 8; i += 2)
                    {
                        var a = crowd[i]; var b = crowd[i + 1];
                        double r = Rand.U01(Seed, a.id, Time, b.id, (int)Salt.Prank);
                        if (r < 0.45 && CanFall(a) && CanFall(b))
                        {
                            var e = Tumble(a, h.causeEventId, Look.Bonk, Words(a.id, $"{a.firstName} and {b.firstName} bump heads", $"{a.Name} and {b.Name} reach for the same coin"), "Bonk. Neither gets the coin.");
                            CountToppled(PrankOf(e), e);
                            if (CanFall(b)) { var e2 = Tumble(b, e.id, Look.Bonk, $"{b.Name} sees stars as well", "Quite pretty ones.", 1); CountToppled(PrankOf(e2), e2); }
                        }
                        else if (r < 0.7 && !AreFamily(a, b) && !a.offMapResident && !b.offMapResident)
                        {
                            var q = Record(SimEventType.Quarrel, $"{a.Name} and {b.Name} fight over a coin", "Both saw it first.", 2, C(h.causeEventId), C(a.id, b.id), PositionNow(a), false, Look.Quarrel);
                            AdjustAffinity(a, b, -20, q.id);
                        }
                        else if (!a.offMapResident && !b.offMapResident) Meet(a, b, h.causeEventId, "splits a handful of coins with", false);
                    }
                    long again = (IsLed(h) ? 4 : 7) * SimTime.Minute;
                    if (Time + again < h.until) Schedule(Time + again, TaskKind.HappeningStep, id);
                    break;
                }
                case HappeningKind.Dance:
                {
                    if (Time - h.start < 14 * SimTime.Minute) { Schedule(h.start + 14 * SimTime.Minute, TaskKind.HappeningStep, id); return; }
                    // who you end up dancing with is not up to you
                    var floor = Within(h.pos, h.radius + 3f, c => c.activity.kind == ActivityKind.Festival && !c.offMapResident && c.AgeYears(Time) >= 14 && !h.hit.Contains(c.id));
                    int met = 0;
                    for (int i = 0; i < floor.Count && met < 3; i++)
                    {
                        if (h.hit.Contains(floor[i].id)) continue;
                        Citizen partner = null;
                        for (int j = i + 1; j < floor.Count; j++)
                            if (!h.hit.Contains(floor[j].id) && !AreFamily(floor[i], floor[j]) && (partner == null || (CanCourt(floor[i], floor[j]) && !CanCourt(floor[i], partner)))) partner = floor[j];
                        if (partner == null) continue;
                        h.hit.Add(floor[i].id); h.hit.Add(partner.id);
                        Meet(floor[i], partner, h.causeEventId, "finds themselves dancing with", false);
                        met++;
                    }
                    // (while the line is on its way there is no telling who dances with whom)
                    if (IsLed(h) && h.hit.Count < 6 && Time + 6 * SimTime.Minute < h.until) Schedule(Time + 6 * SimTime.Minute, TaskKind.HappeningStep, id);
                    break;
                }
            }
        }

        /// <summary>Old mischief is swept up overnight.</summary>
        void SweepMischief()
        {
            long old = Time - SimTime.Day;
            Runners.RemoveAll(r => r.end < old);
            Happenings.RemoveAll(h => h.until < old);
            var gone = new List<int>();
            foreach (var kv in _downUntil) if (kv.Value < Time) gone.Add(kv.Key);
            foreach (int id in gone) _downUntil.Remove(id);
            gone.Clear();
            foreach (var kv in _toppled) if (Ledger.Get(kv.Key).time < old) gone.Add(kv.Key);
            foreach (int id in gone) _toppled.Remove(id);
            gone.Clear();
            foreach (var kv in _refunds) if (Ledger.Get(kv.Key).time < old) gone.Add(kv.Key);
            foreach (int id in gone) _refunds.Remove(id);
            // the hay cart is mended and hauled back up the lane; the crow has been out stealing again
            var cart = CartProp();
            if (cart != null && cart.state == 2 && (Cart != null ? Cart.end : cart.placedTime) < old) { cart.state = 0; cart.pos = cart.originalPos; Cart = null; PropVersion[cart.id]++; }
            // wherever the player has left it, somebody takes it back to where it belongs
            else if (Mischief && cart != null && cart.state == 0 && Cart == null && cart.placedTime < old && Vec2.Distance(cart.pos, cart.originalPos) > 0.1f) { cart.pos = cart.originalPos; PropVersion[cart.id]++; }
            // a day later everybody knows about the pebble that somebody has left in the lane
            if (Mischief)
                foreach (var p in Props)
                    if (p.type == PropType.Pebble && p.placedTime > 0 && p.placedTime < old && (p.state == LeftThere || (p.state == 0 && p.causeEventId >= 0))) { p.state = 0; p.causeEventId = -1; }
            var nest = NestProp();
            if (nest?.hoard != null && nest.hoard.Count < 3)
            {
                double r = Rand.U01(Seed, SimTime.DayIndex(Time), 3, 0, (int)Salt.Prank);
                nest.hoard.Add(r < 0.3 ? ItemType.Coin : r < 0.5 ? ItemType.Gear : r < 0.65 ? ItemType.Lens : r < 0.8 ? ItemType.Book : ItemType.Key);
            }
        }

        // ------------------------------------------------------------------ miracles

        static string MiracleTitle(PowerType p) => p switch
        {
            PowerType.FrogRain => "You made it rain frogs", PowerType.CoinShower => "You shook silver out of the sky", PowerType.Tremor => "You stamped your foot",
            PowerType.DanceFever => "You hummed a tune nobody could resist", PowerType.ShootingStar => "You let a star fall", _ => "You whispered to every animal at once",
        };

        SimEvent DoMiracle(PlayerInput input)
        {
            var at = new Vec2(input.x, input.z);
            var act = Intervention(input.power, MiracleTitle(input.power), "It will be talked about for years.", at);
            bool led = input.amount > 0;     // from here on it goes where the finger goes
            switch (input.power)
            {
                case PowerType.FrogRain:
                {
                    var e = Record(SimEventType.Miracle, "It is raining frogs", "Small green ones, mostly. They seem as surprised as anyone.", 3, C(act.id), null, at);
                    if (led) { AddHappening(HappeningKind.Frogs, at, RainReach, 110, e.id); break; }
                    AddHappening(HappeningKind.Frogs, at, 14f, 110, e.id);
                    int hats = 0, n = 0;
                    foreach (var c in Within(at, 15f, x => !IsDown(x)))
                    {
                        if (++n > 14) break;
                        if (c.AgeYears(Time) < 14) { Gather(c, ActivityKind.Play, at, 8f, e.id, 45, 1.6f); continue; }
                        if (hats < 4)
                        {
                            hats++;
                            Record(SimEventType.Startled, Words(c.id, $"A frog lands on {c.Name}'s head", $"{c.Name} is wearing a frog", $"{c.Name} has a new hat. It is a frog"), Words(c.id + 1, "It suits them.", "Neither of them moves for a while.", "Ribbit."), 2, C(e.id), C(c.id), PositionNow(c), false, Look.Frog);
                            if (c.Has(Trait.Timid)) { RunFrom(c, at, e.id, 10); Schedule(Time + 40, TaskKind.Collide, c.id, e.id, 0); }
                            else Interrupt(c, ActivityKind.Distracted, 14 * SimTime.Minute, e.id);
                        }
                        else if (CanFall(c) && Rand.Chance(0.5, Seed, c.id, Time, 0, (int)Salt.Prank))
                        {
                            var s = Tumble(c, e.id, Look.Slip, $"{c.Name} slips on a frog", "The frog is fine.");
                            CountToppled(PrankOf(s), s);
                        }
                        else { RunFrom(c, at, e.id, 9); Schedule(Time + 40, TaskKind.Collide, c.id, e.id, 0); }
                    }
                    break;
                }
                case PowerType.CoinShower:
                {
                    var e = Record(SimEventType.Miracle, "Silver falls from a clear sky", "Everyone remembers, all at once, somewhere they have to be.", 3, C(act.id), null, at);
                    if (led) { SilverAt(AddHappening(HappeningKind.Coins, at, SilverReach, 38, e.id)); break; }
                    AddHappening(HappeningKind.Coins, at, 5f, 26, e.id);
                    int n = 0;
                    foreach (var c in Within(at, 34f, x => !IsDown(x) && x.AgeYears(Time) >= 5)) { if (++n > 18) break; Gather(c, ActivityKind.Fetch, at, 4.2f, e.id, 24, 2.5f); if (n % 4 == 0) Schedule(Time + 40, TaskKind.Collide, c.id, e.id, 0); }
                    break;
                }
                case PowerType.Tremor:
                {
                    var e = Record(SimEventType.Miracle, "The ground gives a hop", "Every cup in the village lands somewhere new.", 3, C(act.id), null, at);
                    int n = 0;
                    foreach (var c in Within(at, 20f, CanFall))
                    {
                        if (++n > 16) break;
                        var t = Tumble(c, e.id, n % 3 == 0 ? Look.Fly : Look.Fall, Words(c.id, $"{c.Name} is bounced off their feet", $"The ground moves. {c.Name} does not keep up", $"{c.Name} sits down with the earth"), "It passes in a moment. The bruise will not.", 4);
                        CountToppled(PrankOf(t), t);
                    }
                    // everything loose goes too, one thing after another
                    int k = 0;
                    foreach (var p in Props) if (IsToy(p.type) && p.active && p.state == 0 && Vec2.Distance(p.pos, at) < 24f) Schedule(Time + 60 + 70 * k++, TaskKind.ToyFalls, p.id, e.id);
                    break;
                }
                case PowerType.DanceFever:
                {
                    var dancers = Within(at, led ? DanceReach : 19f, x => !IsDown(x) && x.AgeYears(Time) >= 5);
                    if (dancers.Count > 20) dancers.RemoveRange(20, dancers.Count - 20);
                    var ids = new int[dancers.Count];
                    for (int i = 0; i < ids.Length; i++) ids[i] = dancers[i].id;
                    var e = Record(SimEventType.Miracle, ids.Length > 1 ? $"Dance fever grips {Count(ids.Length).ToLowerInvariant()} villagers" : "Dance fever is in the air", "Feet first, then everything else.", 3, C(act.id), ids, at, false, Look.Dance);
                    if (led) { DanceTo(AddHappening(HappeningKind.Dance, at, DanceReach, 56, e.id)); break; }
                    AddHappening(HappeningKind.Dance, at, 19f, 50, e.id);
                    int node = OpenNode(at);
                    foreach (var c in dancers)
                    {
                        c.mood = Math.Min(1f, c.mood + 0.25f);
                        SetDirective(c, ActivityKind.Festival, node, PositionNow(c), Time + 48 * SimTime.Minute, e.id, DanceTag);
                    }
                    break;
                }
                case PowerType.ShootingStar:
                {
                    var watchers = Within(at, 40f, x => !IsDown(x));
                    if (watchers.Count > 24) watchers.RemoveRange(24, watchers.Count - 24);
                    var ids = new int[watchers.Count];
                    for (int i = 0; i < ids.Length; i++) ids[i] = watchers[i].id;
                    var e = Record(SimEventType.Miracle, "A star falls over the vale", "For a breath, nobody in Thistlewick says anything at all.", 3, C(act.id), ids, at, false, Look.Wonder);
                    AddHappening(HappeningKind.Star, at, 6f, 12, e.id);
                    int bumps = 0;
                    foreach (var c in watchers)
                    {
                        c.mood = Math.Min(1f, c.mood + 0.1f);
                        // whoever was walking goes on walking for a moment, looking up
                        if (c.activity.kind == ActivityKind.Travel && bumps < 6 && CanFall(c) && Rand.Chance(0.8, Seed, c.id, Time, 0, (int)Salt.Hit))
                        {
                            bumps++;
                            var b = Tumble(c, e.id, Look.Bonk, Words(c.id, $"{c.Name} walks into a post, looking up", $"{c.Name} sees two kinds of stars", $"{c.Name} forgets to look where they are going"), Words(c.id + 1, "It was worth it.", "The post did not move.", "They make a wish anyway."));
                            CountToppled(PrankOf(b), b);
                        }
                        else Interrupt(c, ActivityKind.Distracted, 13 * SimTime.Minute, e.id);
                    }
                    foreach (var c in watchers)
                    {
                        int age = c.AgeYears(Time);
                        if (age < 7 || age > 22 || c.offMapResident || c.marks.ContainsKey("spark:optics") || (!c.Has(Trait.Curious) && !Rand.Chance(0.35, Seed, c.id, Time, 0, (int)Salt.Prank))) continue;
                        Spark(c, "optics", e.id, "watches the star all the way down and has to know where it went");
                        break;
                    }
                    int met = 0;
                    for (int i = 0; i < watchers.Count && met < 2; i++)
                        for (int j = i + 1; j < watchers.Count; j++)
                            if (Vec2.Distance(PositionNow(watchers[i]), PositionNow(watchers[j])) < 7f && CanCourt(watchers[i], watchers[j])) { Meet(watchers[i], watchers[j], e.id, "makes the same wish as", false); met++; break; }
                    break;
                }
                default:
                {
                    var e = Record(SimEventType.Miracle, "Stampede!", "Goats, pigs and sheep have somewhere to be, and the village is in the way.", 3, C(act.id), null, at);
                    if (led) { CallHerd(at, new Vec2(input.dx, input.dz), e.id); break; }
                    for (int i = 0; i < 12; i++)
                    {
                        var run = VillageLayout.StampedeRuns[i % VillageLayout.StampedeRuns.Length];
                        LetLoose(i % 4 == 0 ? RunnerKind.Goat : i % 4 == 1 ? RunnerKind.Pig : RunnerKind.Sheep, 0.052f - (i / 3) * 0.002f, 15 + i * 26, e.id, Aside(run, ((i * 7) % 5 - 2) * 0.8f), 3);
                    }
                    break;
                }
            }
            return act;
        }

        // ------------------------------------------------------------------ what a toy would do right now

        /// <summary>
        /// How many people a toy would get if it went off now. A promise, not a head count: it goes by where everybody will be
        /// by the time the thing reaches them, with the same reckoning the thing itself uses. Pure query.
        /// </summary>
        public int InReach(Prop p)
        {
            if (p.type == PropType.Barrels)
            {
                RefreshStanding();
                var taken = new HashSet<int>();
                for (int i = 0; i < VillageLayout.BarrelRuns.Length; i++) BarrelPath(VillageLayout.BarrelRuns[i], Time + 20 + i * 45, taken);
                return taken.Count;
            }
            if (p.type == PropType.GoatGate) return WouldCatch(Goats, GoatSpeed, 30, 40, 2);
            int n = 0;
            foreach (var c in Citizens)
            {
                if (!CanFall(c)) continue;
                var at = PositionNow(c);
                bool hit = p.type switch
                {
                    PropType.ChapelBell => !c.offMapResident && Vec2.Distance(at, p.pos) < 50f && SameBank(at, VillageLayout.BellCrowd),
                    PropType.Beehive => Vec2.Distance(at, p.pos) < 20f,
                    PropType.Laundry => Vec2.Distance(at, p.pos) < 17f,
                    PropType.MelonStall => c.activity.kind == ActivityKind.Travel && WillPass(c, VillageLayout.MelonPatch, 3f, 50 * SimTime.Minute),
                    _ => WillPass(c, p.pos, SignReach - 0.3f, SignWaits),
                };
                if (hit) n++;
            }
            return Math.Min(n, p.type switch { PropType.Beehive => 3, PropType.Laundry => 6, PropType.ShopSign => 1, PropType.ChapelBell => 16, _ => 99 });
        }

        /// <summary>Its number is a crowd that comes running, not people who go down.</summary>
        public static bool Gathers(PropType t) => t == PropType.ChapelBell;

        static bool NearPath(Vec2 at, Vec2[] path, float within)
        {
            for (int i = 0; i + 1 < path.Length; i++) if (Vec2.DistanceToSegment(at, path[i], path[i + 1], out _) < within) return true;
            return false;
        }

        static string ToyHint(PropType t, int n) => t switch
        {
            PropType.Barrels => n == 1 ? "Someone is standing in the barrels' way" : $"{Count(n)} people are standing in the barrels' way",
            PropType.GoatGate => n == 1 ? "The goats have their eye on someone" : $"The goats have their eye on {Count(n).ToLowerInvariant()} people",
            PropType.ChapelBell => $"{Count(n)} people would come running to the bell",
            PropType.Beehive => "Someone is very close to the beehive",
            PropType.Laundry => "The washing is only held by one peg",
            PropType.MelonStall => "Someone is about to walk past the melons",
            _ => "Someone is about to walk under the loose sign",
        };

        void ToyOpportunities(List<Opportunity> list)
        {
            if (!Mischief) return;
            foreach (var p in Props)
            {
                if (!IsToy(p.type) || !p.active || p.state != 0) continue;
                int n = InReach(p);
                if (n <= 0 || (p.type == PropType.ChapelBell && n < 4)) continue;
                float heat = p.type == PropType.ShopSign ? 0.99f : p.type == PropType.ChapelBell ? 0.55f : Math.Min(0.98f, 0.62f + 0.09f * n);
                list.Add(new Opportunity { pos = p.pos, power = PowerType.Nudge, targetId = p.id, hint = ToyHint(p.type, n), heat = heat });
            }
        }
    }
}
