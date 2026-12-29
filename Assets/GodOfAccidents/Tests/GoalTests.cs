using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GOA.Sim;
using NUnit.Framework;

namespace GOA.Tests
{
    /// <summary>
    /// Every goal must be reachable by a player using only the powers on the buttons. Each test plays the way the
    /// goal's hint says, through Timeline.Act (exactly what a button press does), and must get the tick in fair game time.
    /// What was tried goes to Logs/goal-report.txt so a failure says why.
    /// </summary>
    public class GoalTests
    {
        static readonly ulong[] Seeds = { 1, 2026, 77 };

        static void Report(string line) => File.AppendAllText("Logs/goal-report.txt", line + Environment.NewLine);

        static bool Done(World w, string prefix)
        {
            var s = Challenges.Evaluate(w);
            foreach (var st in s.steps) if (st.text.StartsWith(prefix)) return st.done;
            Assert.Fail("no goal starting with: " + prefix);
            return false;
        }

        static void Advance(Timeline t, long dt) => t.AdvanceTo(t.World.Time + dt);

        /// <summary>Wait (as a player would) until there is energy for this power.</summary>
        static bool WaitForEnergy(Timeline t, PowerType p)
        {
            for (int i = 0; i < 300 && t.World.Energy + 1e-4f < World.CostOf(p); i++) Advance(t, 10 * SimTime.Minute);
            return t.World.Energy + 1e-4f >= World.CostOf(p);
        }

        static bool Outside(World w, Citizen c) => c.IsActive && !c.offMapResident && w.IsAwakeOutside(c);

        static bool Beckon(Timeline t, Citizen a, Citizen b)
        {
            if (!WaitForEnergy(t, PowerType.Beckon)) return false;
            var r = t.Act(PlayerInput.BeckonTo(a.id, b.id));
            if (!r.ok) return false;
            Advance(t, 150 * SimTime.Minute);   // the walk (about 54 m an hour) and the talk
            return true;
        }

        /// <summary>Step through the day looking for two people a Beckon could join, then beckon them.</summary>
        static bool BeckonFirst(Timeline t, Func<World, Citizen, Citizen, bool> pair, int hours, out Citizen a, out Citizen b)
        {
            a = b = null;
            for (int h = 0; h < hours; h++)
            {
                var w = t.World;
                foreach (var x in w.Citizens)
                {
                    if (!Outside(w, x)) continue;
                    foreach (var y in w.Citizens)
                    {
                        if (y.id == x.id || !Outside(w, y) || Vec2.Distance(w.PositionNow(x), w.PositionNow(y)) > World.BeckonRange) continue;
                        if (!pair(w, x, y)) continue;
                        if (Beckon(t, x, y)) { a = x; b = y; return true; }
                    }
                }
                Advance(t, SimTime.Hour);
            }
            return false;
        }

        static Timeline NewSandbox(ulong seed)
        {
            var t = new Timeline(seed, ScenarioDef.Sandbox);
            t.AdvanceTo(World.StartTime + 3 * SimTime.Hour);   // mid-morning: people are about
            return t;
        }

        [Test]
        public void UseADivinePower([ValueSource(nameof(Seeds))] ulong seed)
        {
            var t = NewSandbox(seed);
            var c = t.World.Citizens.First(x => Outside(t.World, x));
            Assert.IsTrue(t.Act(PlayerInput.DistractCitizen(c.id)).ok);
            Assert.IsTrue(Done(t.World, "Cause your first accident"));
        }

        [Test]
        public void BeckonBringsStrangersTogetherThenFriends([ValueSource(nameof(Seeds))] ulong seed)
        {
            var t = NewSandbox(seed);
            bool ok = BeckonFirst(t, (w, x, y) => x.Rel(y.id) == null && !w.AreFamily(x, y), 24, out var a, out var b);
            Report($"seed {seed} meet: beckoned={ok} {a?.Name} -> {b?.Name}, met={Done(t.World, "Bring two strangers")}");
            Assert.IsTrue(ok, "never found two strangers outdoors to beckon");
            Assert.IsTrue(Done(t.World, "Bring two strangers together"), "a beckon must make a meeting");
            // a second beckon of the same pair makes them friends
            for (int i = 0; i < 24 && !(Outside(t.World, a) && Outside(t.World, b) && Vec2.Distance(t.World.PositionNow(a), t.World.PositionNow(b)) <= World.BeckonRange); i++) Advance(t, SimTime.Hour);
            Assert.IsTrue(Beckon(t, a, b), "could not beckon the same pair again within a day");
            Report($"seed {seed} friends: affinity {a.Rel(b.id)?.affinity:0} kind {a.Rel(b.id)?.kind}, goal={Done(t.World, "Turn a meeting")}");
            Assert.IsTrue(Done(t.World, "Turn a meeting you caused into a friendship"));
        }

        [Test]
        public void ABeckonLeadsToAMeeting()
        {
            // the waiting one used to leave just before the other arrived, one time in four
            int tried = 0, met = 0;
            foreach (ulong seed in Seeds)
            {
                var w = new World(seed, ScenarioDef.Sandbox);
                for (int hour = 8; hour <= 18; hour += 2)
                {
                    w.AdvanceTo(hour * SimTime.Hour + 600);
                    var about = w.Citizens.Where(c => Outside(w, c)).ToList();
                    for (int k = 0; k + 1 < about.Count && k < 16; k += 2)
                    {
                        var copy = World.FromSnapshot(w.ToSnapshot());
                        int before = copy.Ledger.Count;
                        if (!copy.Apply(PlayerInput.BeckonTo(about[k].id, about[k + 1].id)).ok) continue;
                        copy.AdvanceTo(copy.Time + 150 * SimTime.Minute);
                        tried++;
                        if (copy.Ledger.Events.Skip(before).Any(e => e.type == SimEventType.Meeting && e.roots.Length > 0 && e.actors.Contains(about[k].id) && e.actors.Contains(about[k + 1].id))) met++;
                    }
                }
            }
            Assert.Greater(tried, 40);
            Assert.GreaterOrEqual(met / (double)tried, 0.93, $"{met} of {tried} beckons led to a meeting");
        }

        [Test]
        public void BeckonACuriousChildToAMakerForASpark([ValueSource(nameof(Seeds))] ulong seed)
        {
            var t = NewSandbox(seed);
            bool Maker(Citizen m) => m.occupation == Occupation.Tinkerer || m.occupation == Occupation.Scholar;
            int kids = t.World.Citizens.Count(c => c.IsActive && c.Has(Trait.Curious) && c.AgeYears(t.World.Time) <= 20);
            int makers = t.World.Citizens.Count(c => c.IsActive && Maker(c));
            // if the meeting fizzles (someone is called away), a player beckons again
            bool ok = false; Citizen a = null, b = null;
            for (int i = 0; i < 3 && !Done(t.World, "Wake a spark"); i++)
                ok |= BeckonFirst(t, (w, x, y) => x.Has(Trait.Curious) && x.AgeYears(w.Time) <= 20 && Maker(y), 72, out a, out b);
            Report($"seed {seed} spark: curious young {kids}, makers {makers}, beckoned={ok} {a?.Name} -> {b?.Name}, goal={Done(t.World, "Wake a spark")}");
            Assert.IsTrue(ok, $"no curious child and maker outdoors together in 3 days (curious young {kids}, makers {makers})");
            Assert.IsTrue(Done(t.World, "Wake a spark of wonder"));
        }

        [Test]
        public void BeckonSinglesIntoARomance([ValueSource(nameof(Seeds))] ulong seed)
        {
            var t = NewSandbox(seed);
            int tries = 0;
            var tried = new HashSet<long>();
            long Key(Citizen x, Citizen y) => (long)Math.Min(x.id, y.id) << 20 | (uint)Math.Max(x.id, y.id);
            for (int day = 0; day < 8 && !Done(t.World, "Kindle a romance"); day++)
            {
                // the hint: single grown-ups of about the same age; romantic ones first, then anyone ("try another pair")
                int d = day;
                // romantic pairs first, then anyone untried, then the same pairs again
                if (BeckonFirst(t, (w, x, y) => w.CanCourt(x, y) && (d >= 4 || !tried.Contains(Key(x, y))) && (d >= 2 || x.Has(Trait.Romantic) || y.Has(Trait.Romantic)),
                        24, out var a, out var b))
                { tried.Add(Key(a, b)); tries++; }
                Advance(t, 3 * SimTime.Hour);
            }
            Report($"seed {seed} romance: beckons {tries}, goal={Done(t.World, "Kindle a romance")}");
            Assert.IsTrue(Done(t.World, "Kindle a romance"), $"no romance after {tries} beckons of single pairs");
        }

        [Test]
        public void BeckonAYoungsterToAMentorForAnApprenticeship([ValueSource(nameof(Seeds))] ulong seed)
        {
            var t = NewSandbox(seed);
            bool Mentor(World w, Citizen m) => (m.occupation == Occupation.Tinkerer || m.occupation == Occupation.Scholar) && m.AgeYears(w.Time) >= 28
                                              && (m.Has(Trait.Kind) || m.HasMark("lonely") || m.Has(Trait.Curious));
            bool Young(World w, Citizen c) { int a = c.AgeYears(w.Time); return c.Has(Trait.Curious) && a >= 7 && a <= 19; }
            int youngs = t.World.Citizens.Count(c => c.IsActive && Young(t.World, c)), mentors = t.World.Citizens.Count(c => c.IsActive && Mentor(t.World, c));
            bool ok = false; Citizen a = null, b = null;
            for (int i = 0; i < 3 && !Done(t.World, "Set a youngster"); i++)
                ok |= BeckonFirst(t, (w, x, y) => Young(w, x) && Mentor(w, y), 72, out a, out b);
            Report($"seed {seed} apprentice: youngsters {youngs}, mentors {mentors}, beckoned={ok} {a?.Name} -> {b?.Name}, goal={Done(t.World, "Set a youngster")}");
            Assert.IsTrue(ok, $"no youngster and mentor outdoors together in 3 days (youngsters {youngs}, mentors {mentors})");
            Assert.IsTrue(Done(t.World, "Set a youngster on a new path"));
        }

        [Test]
        public void NudgeTheCartOrLanternForAChainOfThree([ValueSource(nameof(Seeds))] ulong seed)
        {
            // the hay cart while people are on the green (around noon)
            var t = new Timeline(seed, ScenarioDef.Sandbox);
            t.AdvanceTo(World.StartTime + 6 * SimTime.Hour);
            var cart = t.World.Props.First(p => p.type == PropType.Cart);
            bool cartOk = t.Act(PlayerInput.Nudge(cart.id, cart.pos)).ok;
            Advance(t, 24 * SimTime.Hour);   // the builders start mending the well next morning
            int depthCart = t.World.Ledger.Events.Where(e => e.roots.Length > 0).Select(e => e.depth).DefaultIfEmpty(0).Max();
            bool cartChain = Done(t.World, "Start a chain reaction three");
            // or the lantern after dark
            var t2 = new Timeline(seed, ScenarioDef.Sandbox);
            t2.AdvanceTo(World.StartTime + 14 * SimTime.Hour);   // 20:00
            var lantern = t2.World.Props.First(p => p.type == PropType.Lantern);
            t2.Act(PlayerInput.Nudge(lantern.id, lantern.pos));
            Advance(t2, 3 * SimTime.Hour);
            int depthLantern = t2.World.Ledger.Events.Where(e => e.roots.Length > 0).Select(e => e.depth).DefaultIfEmpty(0).Max();
            bool lanternChain = Done(t2.World, "Start a chain reaction three");
            Report($"seed {seed} chain3: cart ok={cartOk} depth {depthCart} goal={cartChain}; lantern depth {depthLantern} goal={lanternChain}");
            Assert.IsTrue(cartChain, $"the hay cart should make a chain of three (depth {depthCart})");
            Assert.IsTrue(lanternChain, $"the lantern after dark should make a chain of three (depth {depthLantern})");
        }

        [Test]
        public void LanternFireAndAGustForAChainOfSix([ValueSource(nameof(Seeds))] ulong seed)
        {
            var t = new Timeline(seed, ScenarioDef.Sandbox);
            // 23:00 on the first dry night: the tavern has emptied and no rain will damp the flames
            int night = 0;
            for (; ; night++)
            {
                t.AdvanceTo(World.StartTime + 17 * SimTime.Hour + night * SimTime.Day);
                var wx = t.World.Weather;
                if (wx != Weather.Rain && wx != Weather.Storm && wx != Weather.Snow) break;
                Assert.Less(night, 14, "two weeks without a dry night");
            }
            var lantern = t.World.Props.First(p => p.type == PropType.Lantern);
            Assert.IsTrue(t.Act(PlayerInput.Nudge(lantern.id, lantern.pos)).ok, "the lantern can be nudged late at night");
            Advance(t, 15 * SimTime.Minute);
            // gust from the tavern toward the middle of the village
            var tavern = t.World.Buildings.First(b => b.type == BuildingType.Tavern);
            // aimed at the nearest cottage, as a player would
            var house = t.World.Buildings.Where(b => b.type == BuildingType.House && b.Complete).OrderBy(b => Vec2.Distance(b.pos, tavern.pos)).First();
            var dir = (house.pos - tavern.pos).Normalized;
            if (WaitForEnergy(t, PowerType.Gust)) t.Act(PlayerInput.GustAt(tavern.pos, dir));
            Advance(t, 24 * SimTime.Hour);   // the night's fire, then the next day's rebuilding and the evening's toasts
            int depth = t.World.Ledger.Events.Where(e => e.roots.Length > 0).Select(e => e.depth).DefaultIfEmpty(0).Max();
            Report($"seed {seed} chain6: depth {depth}, goal={Done(t.World, "A chain reaction six")}");
            Assert.IsTrue(Done(t.World, "A chain reaction six links long"), $"deepest chain was {depth}");
        }

        /// <summary>The long goals: a player who makes friends, matches and apprentices, then fast-forwards.</summary>
        [Test, Timeout(600000)]
        public void LongGoalsComeWithTimeAndAHelpingHand()
        {
            var t = NewSandbox(2026);
            // help as the hints say: an apprenticeship and a couple of romances, then let the seasons turn
            bool Maker(World w, Citizen m) => (m.occupation == Occupation.Tinkerer || m.occupation == Occupation.Scholar);
            BeckonFirst(t, (w, x, y) => x.Has(Trait.Curious) && x.AgeYears(w.Time) >= 7 && x.AgeYears(w.Time) <= 19 && Maker(w, y), 72, out _, out _);
            for (int i = 0; i < 4; i++) BeckonFirst(t, (w, x, y) => w.CanCourt(x, y), 24, out _, out _);
            var reached = new Dictionary<string, int>();
            string[] goals = { "Grow the hamlet into a village", "A village of 50 souls", "See an invention change the vale", "Grow the village into a market town" };
            for (int year = 1; year <= 10; year++)
            {
                t.AdvanceTo(year * SimTime.Year);
                foreach (var g in goals) if (!reached.ContainsKey(g) && Done(t.World, g)) reached[g] = year;
                if (reached.Count == goals.Length) break;
            }
            Report("long goals (seed 2026): " + string.Join(", ", goals.Select(g => $"{g}: {(reached.TryGetValue(g, out var y) ? "year " + y : "NOT in 10 years")}")) + $"; pop {t.World.Population}, era {t.World.Era}");
            foreach (var g in goals) Assert.IsTrue(reached.ContainsKey(g), $"'{g}' not reached in 10 years (pop {t.World.Population}, era {t.World.Era})");
        }

        [Test]
        public void EveryGoalInEveryModeHasAHint()
        {
            foreach (var sc in ScenarioDef.All)
            {
                var w = new World(sc.fixedSeed != 0 ? sc.fixedSeed : 1, sc);
                var s = Challenges.Evaluate(w);
                for (int i = 0; i < s.steps.Count; i++)
                    Assert.IsFalse(string.IsNullOrWhiteSpace(i < s.hints.Count ? s.hints[i] : null), $"{sc.id}: '{s.steps[i].text}' has no hint");
            }
        }

        [Test]
        public void ABeckonReplaysIdentically()
        {
            var t = NewSandbox(1);
            BeckonFirst(t, (w, x, y) => !w.AreFamily(x, y), 24, out var a, out _);
            Assert.IsNotNull(a, "no beckon happened");
            Advance(t, 5 * SimTime.Hour);
            Assert.AreEqual(t.World.StateHash(), t.CloneWorld().StateHash(), "a saved game with a Beckon must load to the same world");
        }

        [Test]
        public void BeckonRejectsBadTargets()
        {
            var t = NewSandbox(1);
            var w = t.World;
            var a = w.Citizens.First(x => Outside(w, x));
            Assert.IsFalse(w.Validate(PlayerInput.BeckonTo(a.id, a.id)).ok, "same person twice");
            Assert.IsFalse(w.Validate(PlayerInput.BeckonTo(a.id, -1)).ok, "no second person");
            var far = w.Citizens.FirstOrDefault(x => Outside(w, x) && Vec2.Distance(w.PositionNow(x), w.PositionNow(a)) > World.BeckonRange);
            if (far != null) Assert.IsFalse(w.Validate(PlayerInput.BeckonTo(a.id, far.id)).ok, "too far apart");
        }
    }
}
