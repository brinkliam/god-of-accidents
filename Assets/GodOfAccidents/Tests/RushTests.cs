using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using GOA.Game;
using GOA.Services;
using GOA.Sim;
using NUnit.Framework;
using UnityEngine;
using static GOA.Tests.SimTestUtil;

namespace GOA.Tests
{
    /// <summary>A round against the clock: the village of the day, the clock, the score, what it leaves behind, and what it must not touch.</summary>
    public class RushTests
    {
        const float Pace = RushRound.Pace;
        static readonly DateTime Day = new DateTime(2027, 3, 4, 15, 30, 0);

        [SetUp] public void FreshProfile() => Profile.Pretend(new ProfileData { guided = true });
        [TearDown] public void OwnProfileAgain() => Profile.Pretend(null);

        static RushRound Round(int par = 10000, int today = 0, int ever = 0, string day = "2027-03-04") =>
            new RushRound(new Rush.Village(159, 740, PowerType.FrogRain, par), day, today, ever);

        /// <summary>A round that is over, with so many points on its sheet.</summary>
        static RushRound Played(int points, int today = 0, int ever = 0, string day = "2027-03-04")
        {
            var r = Round(10000, today, ever, day);
            r.Acted(0);
            r.Sheet.points = points;
            r.Tick(RushRound.Length * Pace, 0);
            Assert.IsTrue(r.Over);
            return r;
        }

        static string All(ProfileData d) => JsonUtility.ToJson(d);

        // ------------------------------------------------------------------ the village of the day

        [Test]
        public void EverybodyGetsTheSameVillageOnOneDay()
        {
            for (int i = 0; i < 400; i++)
            {
                var day = new DateTime(2026, 12, 20).AddDays(i);
                var morning = Rush.Of(day.AddMinutes(1)); var night = Rush.Of(day.AddHours(23.98)); var next = Rush.Of(day.AddDays(1));
                Assert.AreEqual((morning.seed, morning.minute, morning.miracle, morning.par), (night.seed, night.minute, night.miracle, night.par), day + ": the same all day long");
                Assert.AreNotEqual(morning.seed, next.seed, day + ": another village tomorrow");
                Assert.AreNotEqual(morning.miracle, next.miracle, day + ": another miracle tomorrow");
                Assert.AreNotEqual(morning.seed % 28 / 7, next.seed % 28 / 7, day + ": another season tomorrow");
            }
        }

        [Test]
        public void EveryVillageHasItsDayBeforeOneComesBack()
        {
            int n = Rush.Picked.Length;
            Assert.GreaterOrEqual(n, 30, "about a month of villages");
            Assert.AreEqual(n, Rush.Picked.Select(v => v.seed).Distinct().Count());
            Assert.AreEqual(n, Enumerable.Range(0, n).Select(i => Rush.Of(Day.AddDays(i)).seed).Distinct().Count());
            Assert.AreEqual(Rush.Of(Day).seed, Rush.Of(Day.AddDays(n)).seed);
            // a clock that is far off is no reason to fall over
            Assert.DoesNotThrow(() => { Rush.Of(DateTime.MinValue); Rush.Of(DateTime.MaxValue); Rush.Of(new DateTime(1999, 12, 31)); });
        }

        [Test]
        public void ADayIsWrittenDownTheSameWayInEveryLanguage()
        {
            var own = Thread.CurrentThread.CurrentCulture;
            try
            {
                foreach (var name in new[] { "en-US", "de-DE", "th-TH", "ar-SA", "fa-IR" })
                {
                    try { Thread.CurrentThread.CurrentCulture = new CultureInfo(name); } catch (CultureNotFoundException) { continue; }
                    Assert.AreEqual("2027-03-04", Rush.Name(Day), name);
                }
            }
            finally { Thread.CurrentThread.CurrentCulture = own; }
        }

        [Test]
        public void ARoundHasADryDayInAnySeasonAndEnergyInNoTime()
        {
            for (ulong seed = 0; seed < 56; seed++)
            {
                var w = new World(seed, ScenarioDef.Rush);
                Assert.AreEqual((long)(seed % 28), SimTime.DayIndex(w.Time), "the village decides the day of the year");
                w.AdvanceTo(SimTime.StartOfDay(w.Time) + 18 * SimTime.Hour);    // (no sudden shower on the way, either)
                Assert.AreEqual(Weather.Clear, w.Weather, "seed " + seed);
            }
            var v = Pretender.Begin(Rush.Picked[0]);
            float full = v.Scenario.maxEnergy;
            Assert.AreEqual(full, v.Energy, 0.01f, "it begins with all there is");
            // everything pushed at once, and three of them can be pushed again within ten seconds
            foreach (var toy in v.Props.Where(p => World.IsToy(p.type) && p.state == 0).ToList()) Assert.IsTrue(v.Apply(PlayerInput.Nudge(toy.id, toy.pos)).ok, toy.type.ToString());
            float left = v.Energy;
            Assert.Less(left, full - 2);
            v.AdvanceTo(v.Time + (long)(10 * Pace));
            Assert.GreaterOrEqual(v.Energy, Mathf.Min(full, left + 3));
        }

        [Test]
        public void ToysAreBackSeveralTimesInARoundAndNowhereElse()
        {
            foreach (var type in new[] { PropType.Barrels, PropType.Laundry, PropType.MelonStall, PropType.Beehive, PropType.GoatGate, PropType.ChapelBell })
            {
                float Rest(ScenarioDef s)
                {
                    var w = new World(56, s);
                    w.AdvanceTo(At(0, 11));
                    var toy = Find(w, type);
                    Assert.IsTrue(w.Apply(PlayerInput.Nudge(toy.id, toy.pos)).ok, type + " in " + s.id);
                    long from = w.Time;
                    Assert.IsTrue(AdvanceUntil(w, from + SimTime.Day, x => x.GetProp(toy.id) is { } p && p.state == 0 || x.Props.Any(q => q.type == type && q.state == 0), 30), type + " in " + s.id);
                    return w.Time - from;
                }
                float rush = Rest(ScenarioDef.Rush), home = Rest(ScenarioDef.Sandbox);
                Assert.LessOrEqual(rush / Pace, RushRound.Length / 1.7f, type + ": at least twice in a round");
                Assert.Greater(home, rush * 1.5f, type + ": the village has all the time in the world");
            }
        }

        /// <summary>
        /// The picked villages have been measured with the way people live now. If this fails after a change to the simulation,
        /// look for new ones: SimBench -goaRush 168 finds candidates, -goaRush -1 measures the ones that are picked.
        /// </summary>
        [Test, Timeout(600000)]
        public void EveryPickedVillageKeepsItsPromise()
        {
            var wrong = new List<string>();
            foreach (var v in Rush.Picked)
            {
                var w = Pretender.Begin(v);
                string who = $"({v.seed}, {v.minute}, {v.miracle}, {v.par})";
                double hour = SimTime.HourOfDay(w.Time);
                if (hour < 9 || hour > 18) wrong.Add(who + " begins at " + hour);
                if (w.Weather != Weather.Clear) wrong.Add(who + " is wet");
                var toys = w.Props.Where(p => World.IsToy(p.type)).ToList();
                if (toys.Any(p => p.state != 0)) wrong.Add(who + " begins with a toy that is resting");
                if (toys.Count(p => !World.Gathers(p.type) && w.InReach(p) > 0) < 4) wrong.Add(who + " has nobody near the toys");
                // somebody who plays well gets every star, and somebody who has to look for everything first gets one
                int best = 0;
                for (ulong dice = 1; dice <= 3 && best < v.par; dice++) best = Math.Max(best, new Pretender(3, 0.75f, dice).Play(v, out _).Points);
                if (best < v.par) wrong.Add($"{who} is too hard: {best} at best");
                var slow = new Pretender(9, 0.25f, 1).Play(v, out _);
                if (slow.Stars < 1 || slow.Points >= v.par) wrong.Add($"{who} is nothing for beginners: {slow.Points}");
            }
            Assert.IsEmpty(wrong, string.Join("\n", wrong));
        }

        [Test]
        public void TheSameVillageAndTheSamePranksGiveTheSameRound()
        {
            var a = new Pretender(3, 0.75f).Play(Rush.Picked[1], out float one);
            var b = new Pretender(3, 0.75f).Play(Rush.Picked[1], out float two);
            Assert.AreEqual(All(a.Sheet), All(b.Sheet));
            Assert.AreEqual(one, two);
        }

        // ------------------------------------------------------------------ the clock

        [Test]
        public void TheClockWaitsForTheFirstPrankAndThenRunsWithTheVillage()
        {
            var r = Round();
            Assert.IsTrue(r.Waiting);
            Assert.AreEqual(75, r.Left(1000));
            r.Tick(99999, 0);
            Assert.AreEqual(75, r.Left(99999), "looking around costs nothing");
            r.Acted(5000);
            Assert.IsFalse(r.Waiting);
            Assert.AreEqual(75, r.Left(5000));
            Assert.AreEqual(65, r.Left(5000 + 10 * Pace), 0.001f);
            Assert.AreEqual(65, r.Left(5000 + 10 * Pace), 0.001f, "while the village stands still, so does the clock");
            r.Acted(5000 + 20 * Pace);
            Assert.AreEqual(55, r.Left(5000 + 20 * Pace), 0.001f, "it is started only once");
            r.Tick(5000 + 74.9 * Pace, 0);
            Assert.IsFalse(r.TimeUp);
            r.Tick(5000 + 75 * Pace, 0);
            Assert.IsTrue(r.TimeUp);
            Assert.AreEqual(0, r.Left(5000 + 80 * Pace));
        }

        [Test]
        public void ALongRunBuysASecondOrTwo()
        {
            var r = Round();
            Assert.AreEqual(0, r.Reached(5), "not before the clock runs");
            r.Acted(0);
            int bought = 0;
            for (int n = 1; n <= 40; n++) bought += r.Reached(n);
            Assert.AreEqual(2, bought);
            Assert.AreEqual(2, r.Bought);
            Assert.AreEqual(77, r.Left(0), 0.001f);
            for (int n = 1; n <= 6; n++) bought += r.Reached(n);
            Assert.AreEqual(3, bought, "the next run can do it again");
            r.Tick(78 * Pace, 6);
            Assert.IsTrue(r.TimeUp);
            Assert.AreEqual(0, r.Reached(5) + r.Reached(12), "nothing is for sale once the time is up");
            Assert.AreEqual(0, r.Left(78 * Pace));
        }

        [Test]
        public void WhatIsUnderWayMayStillArriveButNotForEver()
        {
            double end = RushRound.Length * Pace;
            var quiet = Round(); quiet.Acted(0);
            quiet.Tick(end, 0);
            Assert.IsTrue(quiet.Over, "nothing is going on: that was it");

            var running = Round(); running.Acted(0);
            running.Tick(end, 9);
            Assert.IsTrue(running.TimeUp); Assert.IsFalse(running.Over);
            running.Tick(end + 2 * Pace, 0);
            Assert.IsTrue(running.Over, "the run has ended");

            var endless = Round(); endless.Acted(0);
            endless.Tick(end + (RushRound.LastRun - 0.1) * Pace, 80);
            Assert.IsFalse(endless.Over);
            endless.Tick(end + RushRound.LastRun * Pace, 80);
            Assert.IsTrue(endless.Over, "however long the run is");

            var late = Round(); late.Acted(0);
            late.Acted(end - 1 * Pace);
            late.Tick(end, 0);
            Assert.IsFalse(late.Over, "the barrels pushed at the last second are still rolling");
            late.Tick(end + (RushRound.Fuse - 1) * Pace, 0);
            Assert.IsTrue(late.Over);
        }

        [Test]
        public void ThirtySecondsMoreOnceARoundAndOnlyAtItsEnd()
        {
            var r = Round();
            Assert.IsFalse(r.Extend(), "not before it");
            r.Acted(0);
            Assert.IsFalse(r.CanHaveMore || r.Extend(), "not in the middle of it");
            r.Tick(75 * Pace, 0);
            Assert.IsTrue(r.CanHaveMore);
            Assert.IsTrue(r.Extend());
            Assert.IsTrue(r.Waiting && !r.TimeUp && !r.Over, "it waits for the next prank, as at the beginning");
            Assert.AreEqual(30, r.Left(75 * Pace + 5000));
            r.Acted(80 * Pace);
            Assert.AreEqual(20, r.Left(90 * Pace), 0.001f);
            r.Tick(110 * Pace, 0);
            Assert.IsTrue(r.Over);
            Assert.IsFalse(r.CanHaveMore || r.Extend(), "once is all there is");
        }

        [Test]
        public void MoreTimeBeginsWithEveryToyReady()
        {
            (int pushed, World w) AllPushed(ScenarioDef s)
            {
                var w = new World(56, s);
                w.AdvanceTo(At(0, 11));
                var toys = w.Props.Where(p => World.IsToy(p.type) && p.active && p.state == 0).ToList();
                foreach (var toy in toys)
                {
                    if (w.Energy < 1) w.Apply(PlayerInput.Grant(9));
                    Assert.IsTrue(w.Apply(PlayerInput.Nudge(toy.id, toy.pos)).ok, toy.type + " in " + s.id);
                }
                w.AdvanceTo(w.Time + 27 * SimTime.Minute);      // (by then the sign is down, and nothing is back)
                return (toys.Count, w);
            }
            int Ready(World w) => w.Props.Count(p => World.IsToy(p.type) && p.active && p.state == 0);

            var (all, rush) = AllPushed(ScenarioDef.Rush);
            Assert.Less(Ready(rush), all);
            rush.Apply(PlayerInput.Grant(9));
            Assert.AreEqual(all, Ready(rush), "all of them, however lately they were pushed");
            var barrels = Find(rush, PropType.Barrels);
            Assert.IsTrue(rush.Apply(PlayerInput.Nudge(barrels.id, barrels.pos)).ok);
            long again = rush.Time;
            Assert.IsTrue(AdvanceUntil(rush, again + SimTime.Day, x => x.GetProp(barrels.id).state == 0, 30));
            Assert.GreaterOrEqual(rush.Time - again, 30 * SimTime.Minute, "and then they rest as long as ever, whenever the push before was due to be over");

            var (_, home) = AllPushed(ScenarioDef.Sandbox);
            int before = Ready(home);
            home.Apply(PlayerInput.Grant(9));
            Assert.AreEqual(before, Ready(home), "in the village energy is energy and nothing else");
        }

        [Test]
        public void MoreTimeFindsSomebodyNearTheToysAgain()
        {
            var wrong = new List<string>();
            int empty = 0;
            foreach (var v in Rush.Picked)
            {
                var w = Pretender.Begin(v); var r = new RushRound(v, "");
                new Pretender(3, 0.75f).Play(w, r, out _);
                int points = r.Points;
                List<int> Near() => w.Props.Where(p => World.IsToy(p.type) && !World.Gathers(p.type) && p.state == 0).Select(w.InReach).ToList();
                // the worst that can happen: the last thing of all was a tremor where most people were
                w.Apply(PlayerInput.Grant(9));
                w.Apply(PlayerInput.Miracle(PowerType.Tremor, w.Props.Where(p => World.IsToy(p.type)).OrderByDescending(w.InReach).First().pos));
                w.AdvanceTo(w.Time + 2 * SimTime.Minute);
                if (Near().Count(n => n > 1) < 2) empty++;
                long end = w.Time;
                Assert.IsTrue(r.Extend());
                Rush.Gather(w);
                if (Near().Count(n => n > 1) < 2) wrong.Add($"({v.seed}, {v.minute}): {string.Join(" ", Near())} after {(w.Time - end) / SimTime.Minute} minutes");
                Assert.IsTrue(r.Waiting && r.Left(w.Time) == RushRound.More && r.Points == points, "the clock still waits, and nothing has been counted");
            }
            Assert.IsEmpty(wrong, string.Join("\n", wrong));
            Assert.Greater(empty, 0, "there was something to wait for");
        }

        // ------------------------------------------------------------------ the score

        [Test]
        public void PranksAndRunsCountAsInTheVillage()
        {
            var w = new World(2026, ScenarioDef.Sandbox);
            w.AdvanceTo(At(0, 9.5));
            var home = new ScoreKeeper(); var round = new ScoreKeeper();
            var sheet = new ProfileData();
            round.Use(sheet);
            int most = 0; bool slower = false;
            w.OnEvent += e =>
            {
                home.Event(w, e, true); round.Event(w, e, true);
                most = Math.Max(most, home.Combo);
                Assert.AreEqual(home.Combo, round.Combo); Assert.AreEqual(home.Multiplier, round.Multiplier);
                // only a miracle takes more trouble, where everything goes wrong at once
                Assert.LessOrEqual(sheet.charge, Profile.Data.charge);
                slower |= sheet.charge > 0 && sheet.charge < Profile.Data.charge;
            };
            foreach (var type in new[] { PropType.Barrels, PropType.Beehive, PropType.GoatGate })
            {
                w.Apply(PlayerInput.Grant(9));
                var toy = Find(w, type);
                Assert.IsTrue(w.Apply(PlayerInput.Nudge(toy.id, toy.pos)).ok);
            }
            w.AdvanceTo(w.Time + SimTime.Hour);
            Assert.Greater(most, 5);
            Assert.Greater(sheet.points, 500);
            Assert.AreEqual(Profile.Data.points, sheet.points);
            Assert.AreEqual(Profile.Data.toppled, sheet.toppled);
            Assert.AreEqual(Profile.Data.bestCombo, sheet.bestCombo);
            Assert.IsTrue(slower);
        }

        [Test]
        public void EveryStarTakesMoreThanTheOneBefore()
        {
            foreach (var par in Rush.Picked.Select(v => v.par).Concat(new[] { 5000, 33333 }))
            {
                Assert.AreEqual(0, Rush.Stars(0, par));
                for (int s = 1; s <= 3; s++)
                {
                    int need = Rush.Need(s, par);
                    Assert.AreEqual(s, Rush.Stars(need, par));
                    Assert.AreEqual(s - 1, Rush.Stars(need - 1, par));
                }
                Assert.AreEqual(3, Rush.Stars(int.MaxValue, par));
            }
        }

        [Test]
        public void NobodyIsPromotedInTheMiddleOfARound()
        {
            var s = new ScoreKeeper();
            int ranks = 0; s.OnRank += _ => ranks++;
            var r = Round();
            s.Use(r.Sheet);
            s.Give(5000000);
            Assert.AreEqual(0, ranks);
            Assert.AreEqual(0, Profile.Data.points);
            r.Acted(0); r.Tick(75 * Pace, 0);
            s.Use(null);
            s.Give(Rush.Book(Profile.Data, r).gained);
            Assert.AreEqual(1, ranks, "with what the round is worth, and once");
            Assert.AreEqual(Rush.DailyRank, Profile.Data.points);
        }

        // ------------------------------------------------------------------ what is left of it

        [Test]
        public void AShareCountsForTheRankAndOnlySoMuchADay()
        {
            var d = Profile.Data;
            var b = Rush.Book(d, Played(20000));
            Assert.AreEqual((int)(20000 * Rush.RankShare), b.gained);
            Assert.IsFalse(b.full);
            int sum = b.gained, rounds = 1;
            for (; !b.full; rounds++) { b = Rush.Book(d, Played(20000)); sum += b.gained; Assert.Less(rounds, 100); }
            Assert.AreEqual(Rush.DailyRank, sum, "to the last point");
            Assert.AreEqual(0, Rush.Book(d, Played(90000)).gained, "the day has given all it can");
            Assert.AreEqual(90000, d.rushToday, "the bests go on");
            Assert.AreEqual(rounds + 1, d.rushRounds);
            Assert.AreEqual((int)(20000 * Rush.RankShare), Rush.Book(d, Played(20000, day: "2027-03-05")).gained, "a new day, a new village, a new purse");
        }

        [Test]
        public void ThirtySecondsMoreAreNotCountedTwice()
        {
            var d = Profile.Data;
            var r = Played(20000);
            int first = Rush.Book(d, r).gained;
            Assert.IsTrue(r.Extend());
            r.Acted(0);
            r.Sheet.points = 30000;
            r.Tick(RushRound.More * Pace, 0);
            var b = Rush.Book(d, r);
            Assert.AreEqual((int)(30000 * Rush.RankShare), first + b.gained);
            Assert.AreEqual(first + b.gained, r.Gained);
            Assert.AreEqual(r.Gained, d.rushRank);
            Assert.AreEqual(30000, d.rushBest);
            Assert.AreEqual(1, d.rushRounds, "it is one round");
        }

        [Test]
        public void TheBestOfTheDayAndTheBestEverAreKept()
        {
            var d = Profile.Data;
            var b = Rush.Book(d, Played(20000));
            Assert.IsTrue(b.bestToday); Assert.IsFalse(b.bestEver, "the very first round has nothing to beat");
            var r = Rush.Round(Day, d);
            Assert.AreEqual((20000, 20000), (r.TodayBefore, r.EverBefore));
            b = Rush.Book(d, Played(15000, 20000, 20000));
            Assert.IsFalse(b.bestToday || b.bestEver);
            Assert.AreEqual((20000, 20000), (d.rushToday, d.rushBest));
            b = Rush.Book(d, Played(26000, 20000, 20000));
            Assert.IsTrue(b.bestToday && b.bestEver);
            // the next day starts at nothing, and the best ever stays
            r = Rush.Round(Day.AddDays(1), d);
            Assert.AreEqual((0, 26000), (r.TodayBefore, r.EverBefore));
            b = Rush.Book(d, Played(9000, 0, 26000, "2027-03-05"));
            Assert.IsTrue(b.bestToday); Assert.IsFalse(b.bestEver);
            Assert.AreEqual((9000, 26000), (d.rushToday, d.rushBest));
            Assert.AreEqual(0, Rush.BestOf(d, "2027-03-04"), "yesterday's best is yesterday's");
        }

        // ------------------------------------------------------------------ the village is left alone

        /// <summary>The player's day in the village, everything they have collected, the miracle bar: none of it moves while a round is played.</summary>
        [Test]
        public void ARoundIsPlayedOnASheetOfItsOwn()
        {
            Profile.Pretend(new ProfileData { points = 40000, dayPoints = 1234, dayCombo = 7, bestDay = 9000, bestCombo = 12, bestRun = 800, charge = 0.6f, toppled = 55, laughs = 9, strikes = 2, miracles = 3, guided = true, day = "2027-03-04", rushDay = "2027-03-04", rushToday = 100, rushBest = 200 });
            string before = All(Profile.Data);
            var r = new Pretender(3).Play(Rush.Picked[0], out _);
            Assert.Greater(r.Points, 1000);
            Assert.Greater(r.Sheet.toppled, 10);
            Assert.AreEqual(before, All(Profile.Data), "not a single point before the round is over");

            // and afterwards only what belongs to rounds, and the points for the rank
            var d = Profile.Data;
            var b = Rush.Book(d, r);
            new ScoreKeeper().Give(b.gained);
            Assert.AreEqual(40000 + b.gained, d.points);
            var was = JsonUtility.FromJson<ProfileData>(before);
            float charge = d.charge;
            was.points = d.points; was.charge = charge;     // (a new rank comes with a miracle)
            was.rushDay = d.rushDay; was.rushToday = d.rushToday; was.rushRank = d.rushRank; was.rushBest = d.rushBest; was.rushRounds = d.rushRounds;
            Assert.AreEqual(All(was), All(d));
        }

        [Test]
        public void NothingOfARoundIsEverPutOnTheShelf()
        {
            var dir = Path.Combine(Path.GetTempPath(), "goa-rush-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var shelf = new WorldShelf(dir);
                var home = new Timeline(9, ScenarioDef.Sandbox); home.AdvanceTo(At(3, 10));
                var f = new SaveFile { savedAtUtc = new DateTime(2027, 3, 1, 0, 0, 0, DateTimeKind.Utc).ToString("o"), people = home.World.Population };
                f.timelines.Add(home.ToSave());
                shelf.At("").Write(f, new List<byte[]> { home.Now().Data }, 0);
                string[] Files() => Directory.GetFileSystemEntries(dir, "*", SearchOption.AllDirectories).Select(p => p + " " + (File.Exists(p) ? Convert.ToBase64String(File.ReadAllBytes(p)) : "")).OrderBy(x => x).ToArray();
                var before = Files();

                // it has a place of its own (that of no village), and looking there leaves nothing behind
                string place = shelf.PlaceFor(ScenarioDef.Rush);
                Assert.AreEqual("visit_rush", place);
                Assert.AreEqual(0, shelf.At(place).Generation);
                Assert.IsNull(shelf.At(place).Read());
                Assert.IsFalse(WorldShelf.Keeps(ScenarioDef.Rush), "and nobody may write there");
                foreach (var s in ScenarioDef.All.Where(s => !s.isRush)) Assert.IsTrue(WorldShelf.Keeps(s), s.id);

                new Pretender(3).Play(Rush.Picked[0], out _);
                CollectionAssert.AreEqual(before, Files());
                shelf.Changed();
                Assert.AreEqual(1, shelf.All.Count);
                Assert.AreEqual("", shelf.Latest.place, "Continue is about the village");
                Assert.AreEqual(home.World.Time, shelf.Latest.time);
            }
            finally { Directory.Delete(dir, true); }
        }

        [Test]
        public void TheVillageDoesNotNoticeThatSomebodyIsPlayingElsewhere()
        {
            World Live(bool rounds)
            {
                var w = new World(2026, ScenarioDef.Sandbox);
                w.AdvanceTo(At(0, 9));
                if (rounds) new Pretender(2).Play(Rush.Picked[0], out _);
                var toy = Find(w, PropType.Barrels);
                Assert.IsTrue(w.Apply(PlayerInput.Nudge(toy.id, toy.pos)).ok);
                w.AdvanceTo(At(1, 12));
                return w;
            }
            Assert.AreEqual(Live(false).StateHash(), Live(true).StateHash());
        }
    }

    /// <summary>The one advertisement a round has, and the break there may be between two of them.</summary>
    public class RushAdTests
    {
        ManualClock _clock;
        AdManager _mgr;

        [SetUp]
        public void Setup()
        {
            _clock = new ManualClock { Now = 0 };
            var an = new AnalyticsService(_clock, true, "test");
            _mgr = new AdManager(AdConfig.Default(), new MockAdProvider(), _clock, new EntitlementStore(true, an), an, new FakeGate());
            _mgr.Initialize();
        }

        /// <summary>Somebody plays one round after another, 85 seconds each, and every time the game asks whether there may be a break.</summary>
        [Test]
        public void NoTwoBreaksCloserThanTheGeneralLimits()
        {
            var general = AdConfig.Default();
            var breaks = new List<double>();
            for (int round = 1; round <= 40; round++)
            {
                _clock.Now += 85;
                _mgr.NotifyGameplay();
                if (_mgr.TryShowInterstitial(Placements.RushAgain)) breaks.Add(_clock.Now);
            }
            Assert.IsNotEmpty(breaks);
            Assert.GreaterOrEqual(breaks[0], general.interstitialMinSessionSeconds, "never right after launch");
            for (int i = 1; i < breaks.Count; i++) Assert.GreaterOrEqual(breaks[i] - breaks[i - 1], general.interstitialGlobalCooldownSeconds);
            Assert.LessOrEqual(breaks.Count, general.interstitialMaxPerSession);
            Assert.LessOrEqual(breaks.Count, general.Get(Placements.RushAgain).maxPerSession);
        }

        [Test]
        public void ABreakAnywhereElseCountsHereToo()
        {
            _clock.Now = 1000;
            _mgr.NotifyGameplay();
            Assert.IsTrue(_mgr.TryShowInterstitial(Placements.ReturnToWorldSelect));
            _clock.Now += 85; _mgr.NotifyGameplay();
            Assert.IsFalse(_mgr.TryShowInterstitial(Placements.RushAgain));
        }

        [Test]
        public void ThirtySecondsAreGivenOnceForEveryAdvertisement()
        {
            _clock.Now = 1000;
            int given = 0;
            Assert.IsTrue(_mgr.CanShow(Placements.RushSeconds, out _));
            _mgr.ShowRewarded(Placements.RushSeconds, _ => given++);
            Assert.AreEqual(1, given);
            Assert.IsFalse(_mgr.CanShow(Placements.RushSeconds, out _), "not twice in a row");
            _clock.Now += 80;       // no round is shorter
            Assert.IsTrue(_mgr.CanShow(Placements.RushSeconds, out _));
            Assert.AreNotEqual(Rewards.RushSeconds, Rewards.Describe(Rewards.RushSeconds), "the page says in words what there is to win");
        }

        [Test]
        public void EverythingIsStillATest() => Assert.IsTrue(AdConfig.Default().testMode);
    }
}
