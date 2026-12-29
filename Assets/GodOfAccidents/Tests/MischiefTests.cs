using System;
using System.Collections.Generic;
using System.Linq;
using GOA.Game;
using GOA.Services;
using GOA.Sim;
using NUnit.Framework;
using static GOA.Tests.SimTestUtil;

namespace GOA.Tests
{
    /// <summary>The toys, the miracles, the score and everything that gives the player a reason to try one more thing.</summary>
    public class MischiefTests
    {
        static readonly PropType[] Toys = { PropType.Barrels, PropType.ShopSign, PropType.Laundry, PropType.MelonStall, PropType.ChapelBell, PropType.Beehive, PropType.GoatGate };

        [SetUp] public void FreshProfile() => Profile.Pretend(new ProfileData());
        [TearDown] public void OwnProfileAgain() => Profile.Pretend(null);

        static World Morning(ulong seed, double hour = 9, int day = 0)
        {
            var w = new World(seed, ScenarioDef.Sandbox);
            w.AdvanceTo(At(day, hour));
            return w;
        }

        static World Copy(World w) => World.FromSnapshot(w.ToSnapshot());

        /// <summary>What an act leads to within some minutes, on a copy of the world.</summary>
        static List<SimEvent> After(World w, PlayerInput act, int minutes, out World copy)
        {
            copy = Copy(w);
            int before = copy.Ledger.Count;
            var r = copy.Apply(act);
            Assert.IsTrue(r.ok, r.message);
            copy.AdvanceTo(copy.Time + minutes * SimTime.Minute);
            return copy.Ledger.Events.Skip(before).Where(e => !e.IsIntervention && e.roots.Length > 0).ToList();
        }

        /// <summary>The spot with the most people out and about around it.</summary>
        static Vec2 Busiest(World w, float radius, out int most)
        {
            var best = new Vec2(0, 0); most = -1;
            foreach (var c in w.Citizens)
            {
                if (!w.IsAwakeOutside(c)) continue;
                var at = w.PositionNow(c);
                int n = w.Citizens.Count(o => w.IsAwakeOutside(o) && Vec2.Distance(w.PositionNow(o), at) < radius);
                if (n > most) { most = n; best = at; }
            }
            return best;
        }

        // ------------------------------------------------------------------ old worlds

        [Test, Timeout(600000)]
        public void WorldsFromBeforeTheMischiefLiveExactlyAsTheyDid()
        {
            // measured before any of it existed: if this ever changes, old saves can no longer be lived again
            var w = new World(2026, ScenarioDef.Sandbox, 1);
            w.AdvanceTo(World.StartTime + SimTime.Year);
            Assert.AreEqual(3657328742968342838UL, w.StateHash());
            Assert.IsFalse(w.Props.Any(p => World.IsToy(p.type)));
        }

        [Test, Timeout(600000)]
        public void VillagesFromBeforeThereWereHandsLiveExactlyAsTheyDid()
        {
            // the same for the edition with the toys in it, measured before anything could be taken hold of
            var w = new World(2026, ScenarioDef.Sandbox, 2);
            w.AdvanceTo(World.StartTime + SimTime.Year);
            Assert.AreEqual(16454513357041112891UL, w.StateHash());
        }

        [Test]
        public void AnOldSaveGetsTheToysAndCanStillBeLivedAgain()
        {
            var t = new Timeline(2026, ScenarioDef.Sandbox, 1);
            t.AdvanceTo(At(1, 9));
            t.Act(PlayerInput.Nudge(Pebble(t.World, 0).id, new Vec2(35, 0.2f)));
            t.AdvanceTo(At(3, 11));
            Assert.IsFalse(t.World.Mischief);
            t.Modernise();
            t.Modernise();
            Assert.IsTrue(t.World.Mischief);
            Assert.AreEqual(Toys.Length, t.World.Props.Count(p => World.IsToy(p.type)), "every toy once");
            Assert.IsTrue(t.Act(PlayerInput.Nudge(Find(t.World, PropType.ChapelBell).id, default)).ok);
            t.AdvanceTo(At(4, 12));
            Assert.IsTrue(t.Act(PlayerInput.Miracle(PowerType.FrogRain, new Vec2(4, 2))).ok);
            t.AdvanceTo(At(5, 8));

            var save = t.ToSave();
            Assert.AreEqual(1, save.rules, "its first morning is still lived by the old rules");
            Assert.IsTrue(Timeline.FromSave(save).VerifyHash(save), "lived again from the start");
            var world = t.Now().Data;
            save = t.ToSave();
            Assert.IsTrue(Timeline.FromSave(save, world).VerifyHash(save), "opened from its world file");
            // and a branch from before the upgrade is an old world until it is upgraded too
            Assert.IsFalse(t.Branch(At(2, 9), "b").World.Mischief);
        }

        [Test]
        public void ChallengesKeepTheirOwnRules()
        {
            foreach (var s in ScenarioDef.All.Where(s => s.isChallenge))
            {
                var w = new World(s.fixedSeed != 0 ? s.fixedSeed : 7, s);
                Assert.IsFalse(w.Mischief, s.id);
                Assert.IsFalse(w.Props.Any(p => World.IsToy(p.type)), s.id);
                w.AdvanceTo(At(0, 10));
                Assert.IsFalse(w.Validate(PlayerInput.Miracle(PowerType.FrogRain, new Vec2(0, 0))).ok, s.id);
            }
        }

        // ------------------------------------------------------------------ toys

        [Test]
        public void EveryToyDoesWhatItsNumberPromises()
        {
            var report = new System.Text.StringBuilder();
            foreach (var type in Toys)
            {
                int asked = 0, answered = 0, promised = 0, toppled = 0;
                foreach (ulong seed in new ulong[] { 1, 2026, 77 })
                {
                    var w = new World(seed, ScenarioDef.Sandbox);
                    for (double h = 8; h <= 19; h += 0.75)
                    {
                        w.AdvanceTo(At(0, h));
                        var toy = Find(w, type);
                        int n = w.InReach(toy);
                        if (n < 1) continue;
                        asked++;
                        promised += n;
                        var came = After(w, PlayerInput.Nudge(toy.id, toy.pos), 45, out _);
                        if (came.Any(e => e.actors.Length > 0)) answered++;
                        toppled += came.Count(ScoreKeeper.IsFall);
                    }
                }
                report.Append($"{type} {answered}/{asked} ({toppled} down for {promised} promised)  ");
                Assert.Greater(asked, 0, type + " never has anybody near it");
                Assert.GreaterOrEqual(answered / (double)asked, 0.8, $"{type} promises too much: {answered} of {asked}");
                // these say outright how many will go down
                if (type == PropType.Barrels || type == PropType.GoatGate || type == PropType.ShopSign) Assert.GreaterOrEqual(toppled / (double)promised, 0.8, $"{type}: {toppled} down for {promised} promised");
            }
            Console.WriteLine(report);
        }

        [Test]
        public void AToyRestsAndThenWorksAgain()
        {
            var w = Morning(5);
            foreach (var type in Toys)
            {
                w.Energy = 8;
                var toy = Find(w, type);
                Assert.IsTrue(w.Apply(PlayerInput.Nudge(toy.id, toy.pos)).ok, type.ToString());
                Assert.IsFalse(w.Validate(PlayerInput.Nudge(toy.id, toy.pos)).ok, type + " goes off once");
            }
            w.AdvanceTo(w.Time + 6 * SimTime.Hour);
            w.Energy = 8;
            foreach (var type in Toys) { var toy = Find(w, type); Assert.IsTrue(w.Validate(PlayerInput.Nudge(toy.id, toy.pos)).ok, type + " is put right again"); }
        }

        [Test]
        public void NothingOnTheLooseRunsThroughAWall()
        {
            foreach (ulong seed in new ulong[] { 1, 2026 })
            {
                var w = Morning(seed);
                w.Energy = 8;
                foreach (var type in new[] { PropType.Barrels, PropType.GoatGate }) { var toy = Find(w, type); Assert.IsTrue(w.Apply(PlayerInput.Nudge(toy.id, toy.pos)).ok); }
                Assert.IsTrue(w.Apply(PlayerInput.Miracle(PowerType.Stampede, new Vec2(0, 0))).ok);
                Assert.Greater(w.Runners.Count, 15);
                w.AdvanceTo(w.Time + 3 * SimTime.Hour);   // animals find their way as they go
                foreach (var r in w.Runners)
                {
                    Assert.IsTrue(r.done, $"{r.kind} {r.id} is still running after three hours");
                    Assert.IsFalse(w.PathCrossesBuilding(r.path, out var why), $"{r.kind} {r.id}: {why}");
                    for (float u = 0; u <= 1; u += 0.05f) Assert.Less(Math.Abs(NavGraph.Sample(r.path, u * r.length).x), VillageLayout.WorldHalfSize);
                }
                foreach (var type in Toys)
                {
                    var toy = Find(w, type);
                    foreach (var b in w.Buildings) Assert.IsFalse(w.PathCrossesBuilding(new List<Vec2> { toy.pos + new Vec2(0.01f, 0), toy.pos }), $"{type} stands inside {b.type}");
                }
            }
        }

        [Test]
        public void AGoodPrankIsFreeAndNeverEarnsMoreThanItCost()
        {
            int free = 0, tried = 0;
            foreach (ulong seed in new ulong[] { 1, 2, 3, 2026 })
            {
                var w = new World(seed, ScenarioDef.Sandbox);
                for (double h = 8; h < 18; h += 1.5)
                {
                    w.AdvanceTo(At(0, h));
                    foreach (var type in Toys)
                    {
                        var toy = Find(w, type);
                        if (toy.state != 0 || w.InReach(toy) < 3) continue;
                        var quiet = Copy(w); quiet.Energy = 4;
                        var loud = Copy(w); loud.Energy = 4;
                        loud.Apply(PlayerInput.Nudge(toy.id, toy.pos));
                        quiet.AdvanceTo(quiet.Time + 20 * SimTime.Minute); loud.AdvanceTo(loud.Time + 20 * SimTime.Minute);
                        tried++;
                        Assert.LessOrEqual(loud.Energy, quiet.Energy + 0.01f, "an act must not earn energy");
                        if (loud.Energy > quiet.Energy - 0.05f) free++;
                    }
                }
            }
            Assert.Greater(tried, 10);
            Assert.GreaterOrEqual(free / (double)tried, 0.5, $"most good pranks pay for themselves ({free} of {tried})");
        }

        [Test]
        public void APebbleInSomeonesWayMakesThemFall()
        {
            // the game only spends a push on a pebble when it expects somebody: it should mostly be right, both ways
            int tried = 0, fell = 0, refused = 0, missed = 0;
            foreach (ulong seed in new ulong[] { 3, 11, 2026, 4040 })
                for (int hour = 8; hour <= 18; hour += 2)
                {
                    var w = Morning(seed, hour + 0.5);
                    foreach (var pebble in w.Props.Where(p => p.type == PropType.Pebble && p.active).ToList())
                    {
                        bool soon = w.SomeoneFor(pebble.id);
                        bool hit = After(w, PlayerInput.Nudge(pebble.id, w.SuggestNudgeTarget(pebble.id)), 60, out _).Any(ScoreKeeper.IsFall);
                        if (soon) { tried++; if (hit) fell++; }
                        else { refused++; if (hit) missed++; }
                    }
                }
            Assert.Greater(tried, 40);
            Assert.GreaterOrEqual(fell / (double)tried, 0.75, $"{fell} of {tried} pushes worked");
            Assert.LessOrEqual(missed / (double)refused, 0.2, $"{missed} of {refused} would have worked after all");
        }

        [Test]
        public void APebbleRollsRightUnderTheFootOfWhoeverStandsThere()
        {
            int tried = 0, fell = 0;
            foreach (ulong seed in new ulong[] { 3, 7, 11, 2026, 4040, 340 })
                for (int hour = 8; hour <= 17; hour++)
                {
                    var w = Morning(seed, hour);
                    foreach (var pebble in w.Props.Where(p => p.type == PropType.Pebble && p.active).ToList())
                    {
                        var to = w.SuggestNudgeTarget(pebble.id);
                        var there = w.Citizens.FirstOrDefault(c => w.IsAwakeOutside(c) && c.activity.kind != ActivityKind.Travel && Vec2.Distance(w.PositionNow(c), to) < 0.01f);
                        if (there == null) continue;
                        tried++;
                        if (After(w, PlayerInput.Nudge(pebble.id, to), 3, out _).Any(e => ScoreKeeper.IsFall(e) && e.actors[0] == there.id)) fell++;
                    }
                }
            Assert.Greater(tried, 5);
            Assert.GreaterOrEqual(fell / (double)tried, 0.8, $"{fell} of {tried}");
        }

        [Test]
        public void OnlyGrownUpsCourtMarryAndPlayDice()
        {
            foreach (ulong seed in new ulong[] { 5, 2026 })
            {
                var w = new World(seed, ScenarioDef.Sandbox);
                w.AdvanceTo(6 * SimTime.Year);
                int n = 0;
                foreach (var e in w.Ledger.Events)
                {
                    if (e.type != SimEventType.Courtship && e.type != SimEventType.Marriage && e.type != SimEventType.Gamble) continue;
                    n++;
                    foreach (int id in e.actors) Assert.GreaterOrEqual(w.Citizens[id].AgeYears(e.time), 18, e.title);
                }
                Assert.Greater(n, 5);
            }
        }

        [Test]
        public void NobodyIsKnockedOverIndoorsOrInBed()
        {
            var w = Morning(2026, 2.5, 1);   // the middle of the night
            foreach (var type in Toys)
            {
                w.Energy = 8;
                var toy = Find(w, type);
                if (w.Apply(PlayerInput.Nudge(toy.id, toy.pos)).ok) w.AdvanceTo(w.Time + 10 * SimTime.Minute);
            }
            foreach (var e in w.Ledger.Events)
                if (ScoreKeeper.IsFall(e) && e.actors.Length > 0) Assert.IsFalse(w.GetCitizen(e.actors[0]).AgeYears(e.time) < 5, "small children are left alone: " + e.title);
        }

        // ------------------------------------------------------------------ miracles

        [Test]
        public void EveryMiracleIsWorthTheWait()
        {
            foreach (ulong seed in new ulong[] { 1, 2026, 77 })
                foreach (double hour in new[] { 9.0, 12.5, 17.0 })
                {
                    var w = Morning(seed, hour);
                    var at = Busiest(w, 14, out int most);
                    if (most < 4) continue;
                    for (var m = PowerType.FrogRain; m <= PowerType.Stampede; m++)
                    {
                        var done = After(w, PlayerInput.Miracle(m, at), 40, out var copy);
                        Assert.AreEqual(w.Energy, copy.Energy, 1.6f, "a miracle is paid for with the miracle bar");
                        int points = done.Sum(ScoreKeeper.Worth);
                        Assert.GreaterOrEqual(points, 60, $"{m} at {hour} in {seed} with {most} people about: only {points} points from {done.Count} events");
                    }
                }
        }

        [Test]
        public void PeopleGoBackToTheirLivesAfterwards()
        {
            foreach (ulong seed in new ulong[] { 1, 2026 })
            {
                var w = Morning(seed, 10);
                var at = Busiest(w, 14, out _);
                for (var m = PowerType.FrogRain; m <= PowerType.Stampede; m++) { Assert.IsTrue(w.Apply(PlayerInput.Miracle(m, at)).ok); w.AdvanceTo(w.Time + 12 * SimTime.Minute); }
                w.AdvanceTo(w.Time + 3 * SimTime.Hour);
                foreach (var c in w.Citizens)
                {
                    if (!c.IsActive || c.activity == null) continue;
                    Assert.IsFalse(w.IsDown(c), c.Name + " is still on the ground");
                    Assert.AreNotEqual(ActivityKind.Flee, c.activity.kind, c.Name + " is still running");
                }
                w.AdvanceTo(At(1, 2.5));
                int asleep = w.Citizens.Count(c => c.IsActive && c.activity != null && c.activity.kind == ActivityKind.Sleep), all = w.Citizens.Count(c => c.IsActive && !c.offMapResident);
                Assert.Greater(asleep, all * 0.7, "everybody found their way home to bed");
            }
        }

        // ------------------------------------------------------------------ score and rewards

        static SimEvent Mine(World w, SimEventType type, Look look)
        {
            int act = w.Ledger.Events.Last(e => e.IsIntervention).id;
            return w.Record(type, "test", "", 1, new[] { act }, new[] { 1 }, new Vec2(0, 0), false, look);
        }

        [Test]
        public void ARunMultipliesThenEndsAndARankBringsAMiracle()
        {
            var w = Morning(8);
            w.Apply(PlayerInput.Nudge(Find(w, PropType.ShopSign).id, default));
            var s = new ScoreKeeper();
            int runs = 0, runPoints = 0, rank = -1, charged = 0;
            s.OnRun += (n, p) => { runs = n; runPoints = p; };
            s.OnRank += r => rank = r;
            s.OnCharged += () => charged++;
            for (int i = 0; i < 3; i++) s.Event(w, Mine(w, SimEventType.Tumble, Look.Fall), true);
            Assert.AreEqual(3, s.Combo);
            Assert.AreEqual(2, s.Multiplier);
            Assert.AreEqual(20 + 20 + 40, s.RunPoints);
            Assert.AreEqual(80, Profile.Data.points);
            Assert.AreEqual(3, Profile.Data.toppled);
            s.Tick(ScoreKeeper.Window * 0.5f);
            Assert.AreEqual(3, s.Combo);
            s.Tick(ScoreKeeper.Window * 0.6f);
            Assert.AreEqual(0, s.Combo);
            Assert.AreEqual(3, runs); Assert.AreEqual(80, runPoints);

            // what nobody watches still counts, but never as a run
            s.Event(w, Mine(w, SimEventType.Tumble, Look.Fall), false);
            Assert.AreEqual(0, s.Combo);
            // what fate does on its own is not the player's
            s.Event(w, w.Ledger.Events.First(e => e.roots.Length == 0 && !e.IsIntervention), true);
            Assert.AreEqual(100, Profile.Data.points);

            Assert.Less(Profile.Data.charge, 1f);
            s.Give(Profile.PointsFor(1));
            Assert.AreEqual(1, rank);
            Assert.AreEqual(1, charged);
            Assert.IsTrue(s.Charged);
            Assert.IsTrue(Miracles.Unlocked(PowerType.DanceFever));
            Assert.IsFalse(Miracles.Unlocked(PowerType.Stampede));
            s.Spend();
            Assert.IsFalse(s.Charged);
        }

        [Test]
        public void RanksGetHarderAndEveryMiracleComesWithOne()
        {
            for (int r = 1; r < Profile.Ranks; r++) Assert.Greater(Profile.PointsFor(r), Profile.PointsFor(r - 1));
            for (int r = 2; r < Profile.Ranks; r++) Assert.GreaterOrEqual(Profile.PointsFor(r) - Profile.PointsFor(r - 1), Profile.PointsFor(r - 1) - Profile.PointsFor(r - 2), "no rank is quicker than the one before: " + Profile.Title(r));
            Assert.AreEqual(Miracles.All.Length, Miracles.All.Select(m => m.rank).Distinct().Count());
            Assert.IsTrue(Miracles.All.All(m => m.rank < Profile.Ranks));
            // and it never ends: above the last title there is always another one
            int top = Profile.Ranks - 1;
            Assert.AreEqual("God of Accidents", Profile.Title(top));
            Assert.AreEqual("God of Accidents II", Profile.Title(top + 1));
            Assert.AreEqual("God of Accidents IX", Profile.Title(top + 8));
            for (int r = 1; r < top + 30; r++)
            {
                Assert.AreEqual(r, Profile.RankAt(Profile.PointsFor(r)), "exactly enough is enough: " + Profile.Title(r));
                Assert.AreEqual(r - 1, Profile.RankAt(Profile.PointsFor(r) - 1), "one short is one short: " + Profile.Title(r));
            }
        }

        [Test]
        public void EachDayBringsAGiftAndThreeTasksThatCanBeDone()
        {
            var d = Profile.Data;
            Assert.IsTrue(Today.Roll());
            Assert.IsFalse(Today.Roll(), "one day is one day");
            Assert.AreEqual(1, Today.GiftDay);
            var seen = new HashSet<string>();
            for (int day = 0; day < 60; day++)
            {
                d.day = new DateTime(2027, 1, 1).AddDays(day).ToString("yyyy-MM-dd");
                var t = Today.Tasks;
                Assert.AreEqual(3, t.Select(x => x.count).Distinct().Count(), "three different kinds of thing on " + d.day);
                foreach (var x in t) seen.Add(x.text);
            }
            Assert.GreaterOrEqual(seen.Count, 11, "nearly every task turns up within two months");

            Today.Roll();
            Assert.AreEqual(2, d.daysPlayed);
            Assert.AreEqual(2, Today.GiftDay);
            Assert.Greater(Today.GiftPoints, 100);
            int done = 0, all = 0;
            void Done(Today.Task _) => done++;
            void All() => all++;
            Today.OnTaskDone += Done; Today.OnAllDone += All;
            try
            {
                foreach (Today.Count c in Enum.GetValues(typeof(Today.Count))) { Today.Add(c, 5000); Today.Add(c, 5000); }
                Assert.AreEqual(3, done); Assert.AreEqual(1, all);
                Assert.IsTrue(Today.ChestReady);
                d.chestTaken = true;
                Assert.IsFalse(Today.ChestReady, "the chest opens once");
            }
            finally { Today.OnTaskDone -= Done; Today.OnAllDone -= All; }
        }

        /// <summary>Every wish must be possible with the buttons the player has, by doing what the card says.</summary>
        [Test, Timeout(600000)]
        public void WishesCanBeGrantedByDoingWhatTheySay()
        {
            var asked = new Dictionary<string, int>(); var granted = new Dictionary<string, int>();
            UnityEngine.Random.InitState(5);
            foreach (ulong seed in new ulong[] { 1, 2026, 77, 1000 })
            {
                var w = Morning(seed, 8);
                for (int k = 0; k < 14; k++)
                {
                    w.AdvanceTo(w.Time + 40 * SimTime.Minute);
                    var score = new ScoreKeeper(); score.Charge(1);
                    var book = new WishBook(); book.Clear(0);
                    for (int turn = 0; turn < k % 9; turn++) { book.Tick(w, score, 1); book.Clear(0); }
                    book.Tick(w, score, 1);
                    var wish = book.Current;
                    if (wish == null) continue;
                    string kind = wish.how.Split(new[] { ':', '.', ',' })[0];
                    if (wish.how.StartsWith("Knock")) kind = "Knock someone over";
                    asked[kind] = asked.TryGetValue(kind, out int a) ? a + 1 : 1;
                    if (Grant(w, wish)) granted[kind] = granted.TryGetValue(kind, out int g) ? g + 1 : 1;
                }
            }
            string report = string.Join("; ", asked.Select(a => $"{a.Key}: {(granted.TryGetValue(a.Key, out int g) ? g : 0)} of {a.Value}"));
            Console.WriteLine(report);
            Assert.GreaterOrEqual(asked.Count, 7, report);
            foreach (var kind in asked.Keys) Assert.IsTrue(granted.ContainsKey(kind), "never granted: " + kind + ". " + report);
            Assert.GreaterOrEqual(granted.Values.Sum() / (double)asked.Values.Sum(), 0.6, report);
        }

        static bool Grant(World w, Wish wish)
        {
            PlayerInput act;
            if (wish.power == PowerType.Distract)
            {
                var led = Copy(w); led.Energy = 8; int from = led.Ledger.Count;
                if (LightLeads(led, led.GetCitizen(wish.wisher), led.GetCitizen(wish.other)) < 0) return false;
                led.AdvanceTo(led.Time + 60 * SimTime.Minute);
                for (int i = from; i < led.Ledger.Count; i++) if (wish.granted(led, led.Ledger.Events[i])) return true;
                return false;
            }
            if (wish.toyId >= 0) act = PlayerInput.Nudge(wish.toyId, w.GetProp(wish.toyId).pos);
            else if (wish.power == PowerType.Drop) { int id = wish.other >= 0 ? wish.other : wish.wisher; act = PlayerInput.DropOn(id, w.PositionNow(w.GetCitizen(id))); }
            else if (wish.power == PowerType.Beckon) act = PlayerInput.BeckonTo(wish.wisher, wish.other);
            else if (wish.power == PowerType.FrogRain) act = PlayerInput.Miracle(PowerType.FrogRain, w.PositionNow(w.GetCitizen(wish.wisher)));
            else
            {
                // "make somebody fall": push whatever has the highest number over it, as the card says
                var toy = w.Props.Where(p => World.IsToy(p.type) && p.state == 0 && p.type != PropType.ChapelBell).OrderByDescending(p => w.InReach(p)).First();
                act = PlayerInput.Nudge(toy.id, toy.pos);
            }
            var copy = Copy(w); copy.Energy = 8;
            int before = copy.Ledger.Count;
            if (!copy.Apply(act).ok) return false;
            copy.AdvanceTo(copy.Time + 60 * SimTime.Minute);
            for (int i = before; i < copy.Ledger.Count; i++) if (wish.granted(copy, copy.Ledger.Events[i])) return true;
            return false;
        }

        [Test, Timeout(600000)]
        public void TheVeryFirstPrankOfAGameIsAGoodOne()
        {
            int good = 0; var all = new List<string>();
            for (ulong seed = 1000; seed < 1012; seed++)
            {
                var w = new World(seed, ScenarioDef.Sandbox);
                var (at, fell) = Opening.Find(w, true);
                all.Add($"{seed}: {fell} at {(at < 0 ? "-" : SimTime.FormatShort(at))}");
                if (at >= 0 && fell >= 2) good++;
                if (at < 0) continue;
                // what was found on a copy is what happens to the player
                var again = new World(seed, ScenarioDef.Sandbox);
                again.AdvanceTo(at);
                Assert.AreEqual(fell, Opening.Try(again, Opening.Barrels(again)), "seed " + seed);
            }
            Console.WriteLine(string.Join("; ", all));
            Assert.GreaterOrEqual(good, 10, string.Join("; ", all));
        }

        [Test, Timeout(600000)]
        public void EveryPickedVillageStartsWithThePrankItPromises()
        {
            // somebody's very first minute with the game
            Assert.GreaterOrEqual(Opening.Picked.Length, 20);
            foreach (var p in Opening.Picked)
            {
                var w = new World(p.seed, ScenarioDef.Sandbox);
                var (at, fell) = Opening.Find(w, true);
                Assert.AreEqual(p.minute * SimTime.Minute, at, "village " + p.seed);
                Assert.AreEqual(p.fell, fell);
                Assert.AreEqual(p.fell, Opening.Try(w, Opening.Barrels(w)), "village " + p.seed);
                Assert.GreaterOrEqual(p.fell, 9, "village " + p.seed);
                // and for the first miracle the whole village is at the fair soon after
                w.Apply(PlayerInput.Nudge(Opening.Barrels(w).id, default));
                w.AdvanceTo(at + 120 * SimTime.Minute);
                var green = w.Nav.Node(w.Nav["Green"]).pos;
                Assert.IsTrue(w.IsTownDay(TownKind.Fair), "village " + p.seed);
                Assert.GreaterOrEqual(w.Citizens.Count(c => c.IsActive && w.IsAwakeOutside(c) && Vec2.Distance(w.PositionAt(c, w.Time), green) < 14f), 15, "village " + p.seed);
            }
            for (ulong any = 0; any < 60; any++) Assert.IsTrue(Opening.Picked.Any(p => p.seed == Opening.PickSeed(any)));
        }

        // ------------------------------------------------------------------ the morning paper

        static void Readable(Gazette.Paper p, string about)
        {
            Assert.IsNotEmpty(p.date, about);
            Assert.That(p.stories.Count, Is.InRange(1, 3), about);
            foreach (var s in p.stories)
            {
                Assert.IsNotEmpty(s.head.Trim(), about); Assert.IsNotEmpty(s.text.Trim(), about); Assert.IsNotEmpty(s.icon, about);
                Assert.AreEqual(s.head.ToUpperInvariant(), s.head, "headlines shout: " + s.head);
                Assert.LessOrEqual(s.head.Length, 64, "too long for a headline: " + s.head);
                Assert.LessOrEqual(s.text.Length, 260, "too long to read at breakfast: " + s.text);
                Assert.IsFalse(s.text.Contains("  ") || s.text.Contains("{") || s.text.Contains("..") || s.head.Contains("  "), $"{about}: {s.head} / {s.text}");
                Assert.IsTrue(".!?\"".IndexOf(s.text[s.text.Length - 1]) >= 0, "a sentence ends: " + s.text);
            }
            Assert.AreEqual(p.stories.Count, p.stories.Select(s => s.head).Distinct().Count(), about);
        }

        [Test, Timeout(600000)]
        public void TheMorningPaperAlwaysHasSomethingToSay()
        {
            long from = SimTime.Day + Gazette.Hour, to = from + SimTime.Day;
            var heads = new HashSet<string>();
            foreach (ulong seed in new ulong[] { 7, 159, 2026 })
            {
                var quiet = Morning(seed, 7, 2);
                var none = Gazette.Write(quiet, from, to);
                Assert.IsTrue(none.Quiet, "nobody did anything");
                Readable(none, "a quiet day");
                foreach (int hour in new[] { 9, 13 })
                {
                    var w = Morning(seed, hour, 1);
                    var acts = new List<(string what, PlayerInput act)>();
                    foreach (var p in w.Props) if (World.IsToy(p.type)) acts.Add((p.type.ToString(), PlayerInput.Nudge(p.id, p.pos)));
                    foreach (var p in w.Props) if (!World.IsToy(p.type) && p.active && p.type != PropType.CrowNest) { acts.Add((p.type.ToString(), PlayerInput.Nudge(p.id, p.pos))); if (acts.Count > 11) break; }
                    foreach (var m in Miracles.All) acts.Add((m.name, PlayerInput.Miracle(m.power, Busiest(w, 14, out _))));
                    var c = w.Citizens.First(x => w.IsAwakeOutside(x));
                    acts.Add(("crow", PlayerInput.DropOn(c.id, w.PositionNow(c))));
                    foreach (var (what, act) in acts)
                    {
                        var copy = Copy(w); copy.Energy = 8;
                        if (!copy.Apply(act).ok) continue;
                        copy.AdvanceTo(to);
                        var paper = Gazette.Write(copy, from, to);
                        Readable(paper, $"village {seed}, {what} at {hour}");
                        foreach (var s in paper.stories) heads.Add(s.head);
                        var again = Gazette.Write(copy, from, to);
                        Assert.IsTrue(paper.stories.Select(s => s.head + s.text).SequenceEqual(again.stories.Select(s => s.head + s.text)), "the same day, the same paper");
                    }
                }
            }
            Console.WriteLine(string.Join("; ", heads));
            Assert.GreaterOrEqual(heads.Count, 20, "it does not repeat itself: " + string.Join("; ", heads));
        }

        [Test]
        public void StarsAndPrizesGrowWithTheRank()
        {
            for (int rank = 0; rank < Profile.Ranks + 4; rank++)
            {
                Profile.Data.points = Profile.PointsFor(rank);
                int par = Gazette.Par(rank);
                Assert.AreEqual(3, Gazette.Stars(par, rank)); Assert.AreEqual(2, Gazette.Stars(par - 1, rank)); Assert.AreEqual(0, Gazette.Stars(0, rank));
                Assert.Greater(Gazette.Bonus(3), Gazette.Bonus(2)); Assert.Greater(Gazette.Bonus(2), Gazette.Bonus(1)); Assert.AreEqual(0, Gazette.Bonus(0));
                if (rank == 0) { Assert.AreEqual(100, Profile.Prize(100)); Assert.AreEqual(500, Today.ChestPoints); }
                else { Assert.Greater(par, Gazette.Par(rank - 1)); Assert.Greater(Profile.Prize(200), 200); }
                Assert.AreEqual(0, Profile.Prize(150) % 10, "round numbers");
            }
        }

        [Test]
        public void TheIntroductionNeverCostsAVillage()
        {
            var first = Opening.Picked[0];
            Timeline Village() { var v = new Timeline(first.seed, ScenarioDef.Sandbox); v.AdvanceTo(first.minute * SimTime.Minute); return v; }
            var t = Village();
            Assert.IsTrue(Opening.WorthBeginningAgain(t), "nothing has happened yet");
            Assert.IsTrue(t.Act(PlayerInput.Nudge(Opening.Barrels(t.World).id, default)).ok);
            t.AdvanceTo(t.World.Time + 30 * SimTime.Minute);
            Assert.IsTrue(Opening.WorthBeginningAgain(t), "they left after the first prank");
            for (int i = 0; i < 4; i++)
            {
                t.Act(PlayerInput.Grant(8));
                var r = t.Act(PlayerInput.DropAt(new Vec2(i, 2)));
                Assert.IsTrue(r.ok, r.message);
                t.AdvanceTo(t.World.Time + 20 * SimTime.Minute);   // the crow has to come back first
            }
            Assert.IsFalse(Opening.WorthBeginningAgain(t), "somebody has been playing in it");
            var idle = Village(); idle.AdvanceTo(World.StartTime + SimTime.Day);
            Assert.IsFalse(Opening.WorthBeginningAgain(idle), "a day has gone by");
            var old = new Timeline(2026, ScenarioDef.Sandbox, 1); old.Modernise();
            Assert.IsFalse(Opening.WorthBeginningAgain(old), "a village from before there was anything to push");
        }

        [Test]
        public void PigeonsAreAlwaysSomewhere()
        {
            // on foot, in the air, landing, asleep on the roof and back: a bird without a place used to hide the whole flock
            int lost = Crowd.Lost;
            var herd = new Herd(); var flock = new Pigeons(herd);
            var people = new List<UnityEngine.Vector2> { new UnityEngine.Vector2(3, 3), new UnityEngine.Vector2(-4, 1), new UnityEngine.Vector2(0, -5) };
            for (int i = 0; i < 6000; i++)
            {
                if (i % 500 == 0) flock.Scare(UnityEngine.Vector3.zero, 20);
                herd.Begin();
                flock.Tick(0.03f, i > 2000 && i < 3500, people);
            }
            Assert.AreEqual(lost, Crowd.Lost);
        }

        [Test]
        public void TheNewAdOffersAreOptionalAndLimited()
        {
            var clock = new ManualClock { Now = 1000 };
            var an = new AnalyticsService(clock, true, "test");
            var ads = new AdManager(AdConfig.Default(), new MockAdProvider(), clock, new EntitlementStore(true, an), an, new FakeGate());
            ads.Initialize();
            int gifts = 0, fills = 0;
            for (int i = 0; i < 10; i++) { ads.ShowRewarded(Placements.DoubleGift, _ => gifts++); clock.Now += 200; }
            for (int i = 0; i < 10; i++) { ads.ShowRewarded(Placements.FillMiracle, _ => fills++); clock.Now += 200; }
            Assert.AreEqual(1, gifts, "a gift is doubled once");
            Assert.AreEqual(4, fills, "four fills a session at most");

            int papers = 0;
            for (int i = 0; i < 10; i++) { ads.ShowRewarded(Placements.DoublePaper, _ => papers++); clock.Now += 200; }
            Assert.AreEqual(4, papers, "four papers a session can be doubled");
            // the one after the paper keeps its distance: never twice within five minutes, never more than three in a sitting
            int shown = 0;
            for (int i = 0; i < 60; i++) { ads.NotifyGameplay(); if (ads.TryShowInterstitial(Placements.MorningPaper)) { shown++; Assert.IsFalse(ads.TryShowInterstitial(Placements.MorningPaper)); } clock.Now += 100; }
            Assert.That(shown, Is.InRange(1, 3));
        }
    }
}
