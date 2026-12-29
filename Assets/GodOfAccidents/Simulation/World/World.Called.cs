using System;
using System.Collections.Generic;

namespace GOA.Sim
{
    /// <summary>
    /// Miracles under the player's finger. For as long as it is down, the rain of frogs, the silver, the dance and the
    /// stampede go wherever it goes, and every step of the way is a recorded input like all that is done by hand.
    /// A miracle that is only called down, as in a round against the clock and in older histories, stays where it began
    /// (World.Pranks.cs). The star and the tremor happen in one place, too: there the finger only chooses which.
    /// </summary>
    public sealed partial class World
    {
        /// <summary>How far around the finger it reaches: less than where it comes down by itself, because it gets about.</summary>
        public const float RainReach = 8f, SilverReach = 4f, DanceReach = 9f, HerdReach = 4f;
        const float HerdSpeed = 0.078f;
        /// <summary>How long a frog is in the air. Nobody slips on one that hasn't landed yet.</summary>
        public const int FrogsFall = 66;
        const int LineOfDancers = 24, MostUnderFrogs = 30;

        public static bool CanBeLed(PowerType p) => p == PowerType.FrogRain || p == PowerType.CoinShower || p == PowerType.DanceFever || p == PowerType.Stampede;

        /// <summary>For how long it can be led about, in village time.</summary>
        public static long LedFor(PowerType p) => (p == PowerType.Stampede ? 32 : 20) * SimTime.Minute;

        PowerResult ValidateSteer(PlayerInput input)
        {
            var act = Ledger.Get(input.targetId);
            if (act == null || !act.IsIntervention || !CanBeLed(act.power)) return PowerResult.Fail("Nothing follows.");
            return Time - act.time <= LedFor(act.power) ? new PowerResult { ok = true, eventId = -1 } : PowerResult.Fail("It is over.");
        }

        /// <summary>Whether this came straight from an act of the player.</summary>
        public bool ComesFrom(int cause, int act) => Ledger.Get(cause) is SimEvent e && e.causes.Length > 0 && e.causes[0] == act;

        /// <param name="last">The finger has been lifted.</param>
        void Steers(SimEvent act, Vec2 at, Vec2 way, bool last)
        {
            if (act.power == PowerType.Stampede) { HerdTo(act.id, at, way, last); return; }
            foreach (var h in Happenings)
            {
                if (h.until <= Time || !ComesFrom(h.causeEventId, act.id)) continue;
                h.pos = at;
                Goes(h);
                return;
            }
        }

        /// <summary>It is somewhere else now: whoever is there gets it.</summary>
        void Goes(Happening h)
        {
            switch (h.kind)
            {
                case HappeningKind.Frogs: if (Time - h.start >= FrogsFall) FrogsOn(h); break;
                case HappeningKind.Coins: SilverAt(h); break;
                case HappeningKind.Dance: DanceTo(h); break;
            }
        }

        /// <summary>Whether it goes, or has gone, wherever the finger went.</summary>
        public static bool IsLed(Happening h) => h.kind switch
        {
            HappeningKind.Frogs => h.radius == RainReach, HappeningKind.Coins => h.radius == SilverReach, HappeningKind.Dance => h.radius == DanceReach, _ => false,
        };

        /// <summary>Out of the wall of whatever building this is in.</summary>
        Vec2 InTheOpen(Vec2 at)
        {
            RefreshStanding();
            int inside = Containing(at);
            return inside >= 0 ? Outside(inside, at) : at;
        }

        /// <summary>As near to a place as one gets without crossing the river.</summary>
        static Vec2 OwnBank(Vec2 here, Vec2 to)
        {
            if (SameBank(here, to)) return to;
            float side = here.x > VillageLayout.RiverX(here.z) ? 1 : -1;
            return new Vec2(VillageLayout.RiverX(to.z) + side * (VillageLayout.RiverHalfWidth + 2.5f), to.z);
        }

        // ------------------------------------------------------------------ frogs

        void FrogsOn(Happening h)
        {
            int e = h.causeEventId;
            foreach (var c in Within(h.pos, h.radius, x => !IsDown(x) && !h.hit.Contains(x.id)))
            {
                if (h.hit.Count >= MostUnderFrogs) return;
                h.hit.Add(c.id);
                if (c.AgeYears(Time) < 14) { Gather(c, ActivityKind.Play, h.pos, 6f, e, 45, 1.6f); continue; }
                double r = Rand.U01(Seed, c.id, Time, 1, (int)Salt.Prank);
                if (r < 0.4) FrogHat(c, h.pos, e);
                else if (r < 0.8 && CanFall(c)) CountSlip(c, e);
                else { RunFrom(c, h.pos, e, 9); Schedule(Time + 40, TaskKind.Collide, c.id, e, 0); }
            }
        }

        void CountSlip(Citizen c, int e)
        {
            var s = Tumble(c, e, Look.Slip, Words(c.id, $"{c.Name} slips on a frog", $"{c.Name} and a frog part company"), "The frog is fine.");
            CountToppled(PrankOf(s), s);
        }

        void FrogHat(Citizen c, Vec2 at, int e)
        {
            Record(SimEventType.Startled, Words(c.id, $"A frog lands on {c.Name}'s head", $"{c.Name} is wearing a frog", $"{c.Name} has a new hat. It is a frog"), Words(c.id + 1, "It suits them.", "Neither of them moves for a while.", "Ribbit."), 2, C(e), C(c.id), PositionNow(c), false, Look.Frog);
            if (c.Has(Trait.Timid)) { RunFrom(c, at, e, 10); Schedule(Time + 40, TaskKind.Collide, c.id, e, 0); }
            else Interrupt(c, ActivityKind.Distracted, 14 * SimTime.Minute, e);
        }

        // ------------------------------------------------------------------ silver

        /// <summary>Everybody who can see it runs to where it is falling now.</summary>
        void SilverAt(Happening h)
        {
            int e = h.causeEventId, n = 0;
            foreach (var c in Within(h.pos, 34f, x => !IsDown(x) && x.AgeYears(Time) >= 5))
            {
                if (++n > 18) return;
                bool after = DirectiveOf(c) is Directive d && d.tag == GatherTag && d.causeEventId == e;
                if (after && Vec2.Distance(DirectiveOf(c).pos, h.pos) < 4.5f) continue;    // on their way there already
                if (!SameBank(PositionNow(c), h.pos)) continue;
                var spot = InTheOpen(h.pos + Vec2.FromAngle(c.id * 2.4f) * (0.8f + c.id % 5 * 0.6f));
                SetDirective(c, ActivityKind.Fetch, OpenNode(spot), spot, Time + 24 * SimTime.Minute, e, GatherTag, 2.6f);
                if (!after && n % 4 == 0) Schedule(Time + 40, TaskKind.Collide, c.id, e, 0);
            }
        }

        // ------------------------------------------------------------------ the dance

        public bool IsDancing(Citizen c) => DirectiveOf(c)?.tag == DanceTag;

        /// <summary>
        /// Whoever is near joins the line, and the line goes after the finger: the nearest to it first, the nearest to them
        /// next, and each of them to where the one in front is now.
        /// </summary>
        void DanceTo(Happening h)
        {
            int e = h.causeEventId;
            var line = new List<Citizen>();
            foreach (var c in Citizens) if (DirectiveOf(c) is Directive d && d.tag == DanceTag && d.causeEventId == e && IsAwakeOutside(c) && !IsDown(c)) line.Add(c);
            foreach (var c in Within(h.pos, h.radius, x => !IsDown(x) && x.AgeYears(Time) >= 5))
            {
                if (line.Count >= LineOfDancers) break;
                if (line.Contains(c)) continue;
                c.mood = Math.Min(1f, c.mood + 0.25f);
                line.Add(c);
            }
            var ahead = h.pos; bool first = true;
            while (line.Count > 0)
            {
                int k = 0; float near = float.MaxValue;
                for (int i = 0; i < line.Count; i++) { float d = Vec2.Distance(PositionNow(line[i]), ahead); if (d < near) { near = d; k = i; } }
                var c = line[k]; line.RemoveAt(k);
                var here = PositionNow(c);
                float room = first ? 0.6f : 1.4f; first = false;
                var spot = near > room ? InTheOpen(OwnBank(here, ahead + (here - ahead).Normalized * room)) : here;
                if (!IsDancing(c) || Vec2.Distance(here, spot) > 0.6f) SetDirective(c, ActivityKind.Festival, OpenNode(spot), spot, Time + 40 * SimTime.Minute, e, DanceTag, 3f);
                ahead = here;
            }
        }

        /// <summary>How many people it has got hold of: under the frogs, in the line of a dance, running for silver, or run over by the herd.</summary>
        public int Reached(int act)
        {
            var a = Ledger.Get(act);
            if (a == null) return 0;
            int n = 0;
            if (a.power == PowerType.FrogRain) { foreach (var h in Happenings) if (h.kind == HappeningKind.Frogs && ComesFrom(h.causeEventId, act)) n = h.hit.Count; return n; }
            if (a.power == PowerType.Stampede) { for (int i = act + 1; i < Ledger.Count; i++) { var e = Ledger.Events[i]; if (e.look == Look.Butt && Array.IndexOf(e.roots, act) >= 0) n++; } return n; }
            foreach (var c in Citizens) if (DirectiveOf(c) is Directive d && (d.tag == DanceTag || d.tag == GatherTag) && ComesFrom(d.causeEventId, act) && !IsDown(c)) n++;
            return n;
        }

        // ------------------------------------------------------------------ the stampede

        /// <summary>
        /// A dozen animals come running, from the side that the player sees least of, or from wherever the way to here is
        /// free. They set out from their pasture a while ago, and will go back there when all is over.
        /// </summary>
        void CallHerd(Vec2 at, Vec2 whence, int cause)
        {
            RefreshStanding();
            var home = VillageLayout.Pasture.center;
            if (whence.Length < 0.1f) whence = home - at;
            float side = (float)Math.Atan2(whence.z, whence.x);
            var from = at + Vec2.FromAngle(side) * 17f;
            foreach (float turn in new[] { 0f, 0.5f, -0.5f, 1f, -1f, 1.6f, -1.6f, 2.2f, -2.2f, 2.8f, -2.8f })
            {
                var p = at + Vec2.FromAngle(side + turn) * 17f;
                if (!SameBank(p, at) || VillageLayout.DistanceToRiver(p) < VillageLayout.RiverHalfWidth + 3 || Containing(p) >= 0 || Blocked(p, at)) continue;
                from = p; break;
            }
            var on = (at - from).Normalized; var aside = new Vec2(-on.z, on.x);
            for (int i = 0; i < 12; i++)
            {
                int row = i / 3;
                var p = OwnBank(at, InTheOpen(from - on * (row * 1.8f) + aside * ((i % 3 - 1) * 1.7f + (row % 2) * 0.7f)));
                var r = new Runner { id = _nextMischief++, kind = i % 4 == 0 ? RunnerKind.Goat : i % 4 == 1 ? RunnerKind.Pig : RunnerKind.Sheep, speed = HerdSpeed - row * 0.002f, causeEventId = cause };
                r.path.AddRange(AvoidBuildings(new List<Vec2> { OwnBank(at, home + Vec2.FromAngle(i * 2.4f) * 3f), p }));
                r.length = NavGraph.Length(r.path);
                r.start = Time - (long)(r.length / r.speed); r.end = Time;
                r.ahead.Add(OwnBank(p, InTheOpen(Milling(at, i))));
                Head(r, RunnerPosition(r, Time), r.ahead[0]);
                Runners.Add(r);
                Schedule(Time + 1, TaskKind.RunnerStep, r.id);
            }
        }

        /// <summary>Round the finger, each in a place of its own that is never quite the same.</summary>
        Vec2 Milling(Vec2 at, int i) => at + Vec2.FromAngle(i * 2.4f + Time * 0.0045f) * (0.8f + 0.8f * (float)Math.Sqrt(i));

        void HerdTo(int act, Vec2 at, Vec2 way, bool last)
        {
            RefreshStanding();
            int i = 0;
            foreach (var r in Runners)
            {
                if (!ComesFrom(r.causeEventId, act)) continue;
                var here = RunnerPosition(r, Time);
                var goal = Milling(at, i++);
                float speed = HerdSpeed;
                r.aim = -1; r.left = 0; r.ahead.Clear();
                if (last)
                {
                    // nobody shows them the way any more: on they run, and after whoever they see
                    var on = way.Length > 1.5f ? way.Normalized : (at - here).Normalized;
                    if (on.Length < 0.5f) on = Vec2.FromAngle(i * 0.5f);
                    goal = goal + on * 5f; r.left = 2;
                    r.ahead.Add(OwnBank(here, InTheOpen(goal))); r.ahead.Add(OwnBank(here, InTheOpen(goal + on * 20f + Vec2.FromAngle(i * 2.4f) * 5f)));
                }
                else
                {
                    r.ahead.Add(OwnBank(here, InTheOpen(goal)));
                    // close to the finger they trot round it; the further off, the faster
                    speed = Math.Max(0.02f, Math.Min(HerdSpeed, Vec2.Distance(here, r.ahead[0]) / 75f));
                }
                // what it has run so far, it has run at another speed
                r.start = Time - (long)(RunnerDistance(r, Time) / speed); r.speed = speed;
                if (r.done) { r.done = false; Schedule(Time + 1, TaskKind.RunnerStep, r.id); }
                Head(r, here, r.ahead[0]);
            }
        }
    }
}
