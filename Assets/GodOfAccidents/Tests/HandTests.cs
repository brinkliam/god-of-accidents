using System;
using System.Collections.Generic;
using System.Linq;
using GOA.Game;
using GOA.Services;
using GOA.Sim;
using NUnit.Framework;
using UnityEngine;
using static GOA.Tests.SimTestUtil;
using PlayerInput = GOA.Sim.PlayerInput;

namespace GOA.Tests
{
    /// <summary>What the player does with their own hand: what the village makes of it, and how things move.</summary>
    public class HandTests
    {
        [SetUp] public void FreshProfile() => Profile.Pretend(new ProfileData());
        [TearDown] public void OwnProfileAgain() => Profile.Pretend(null);

        static World Morning(ulong seed, double hour = 10, int day = 0)
        {
            var w = new World(seed, ScenarioDef.Sandbox);
            w.AdvanceTo(At(day, hour));
            return w;
        }

        static World Copy(World w) => World.FromSnapshot(w.ToSnapshot());

        static PowerResult Lift(World w, Prop p, int by = -1) => w.Apply(PlayerInput.Hand(HandStep.Lift, p.id, p.pos, default, by));
        static PowerResult Hit(World w, Prop p, Citizen c, float speed = 14) => w.Apply(PlayerInput.Hand(HandStep.Person, p.id, w.PositionNow(c), new Vec2(speed, 0), c.id));
        static PowerResult Rest(World w, Prop p, Vec2 at, float speed = 0) => w.Apply(PlayerInput.Hand(HandStep.Rest, p.id, at, new Vec2(speed, 0)));

        /// <summary>People who can be knocked over right now.</summary>
        static List<Citizen> Standing(World w, Prop p) =>
            w.Citizens.Where(c => w.IsAwakeOutside(c) && c.AgeYears(w.Time) >= 10 && w.Validate(PlayerInput.Hand(HandStep.Person, p.id, w.PositionNow(c), new Vec2(14, 0), c.id)).ok).ToList();

        static IEnumerable<SimEvent> Since(World w, int from) => w.Ledger.Events.Skip(from);

        // ------------------------------------------------------------------ one push, one act

        [Test]
        public void OneThrowIsOneActHoweverMuchItLeadsTo()
        {
            var w = Morning(2026);
            var quiet = Copy(w);
            var pebble = Pebble(w, 0);
            int from = w.Ledger.Count;
            Assert.IsTrue(Lift(w, pebble).ok);
            Assert.AreEqual(from, w.Ledger.Count, "nothing is written down before anything has come of it");
            var who = Standing(w, pebble).Take(4).ToList();
            Assert.AreEqual(4, who.Count);
            foreach (var c in who) Assert.IsTrue(Hit(w, pebble, c).ok, c.Name);
            Assert.IsFalse(Hit(w, pebble, who[0]).ok, "nobody falls twice at once");
            Assert.IsTrue(Rest(w, pebble, new Vec2(3, 3)).ok);
            w.AdvanceTo(w.Time + 20 * SimTime.Minute); quiet.AdvanceTo(quiet.Time + 20 * SimTime.Minute);
            var acts = Since(w, from).Where(e => e.IsIntervention).ToList();
            Assert.AreEqual(1, acts.Count, "four people, one act");
            foreach (var c in who) Assert.IsTrue(Since(w, from).Any(e => ScoreKeeper.IsFall(e) && e.look == Look.Bowled && e.actors[0] == c.id && e.roots.Contains(acts[0].id)), c.Name);
            Assert.AreEqual(1, Since(w, from).Count(e => e.type == SimEventType.Strike && e.roots.Contains(acts[0].id)), "three with one push are a strike");
            Assert.LessOrEqual(w.Energy, quiet.Energy + 0.01f, "it earns no energy");
            Assert.GreaterOrEqual(w.Energy, quiet.Energy - 0.01f, "and it costs none");

            // taken up again, it is a new act
            Assert.IsTrue(Lift(w, pebble).ok);
            Assert.IsTrue(Hit(w, pebble, Standing(w, pebble)[0]).ok);
            Assert.AreEqual(2, Since(w, from).Count(e => e.IsIntervention));
        }

        [Test]
        public void EverythingLooseDoesItsOwnToPeople()
        {
            var looks = new Dictionary<PropType, Look>
            {
                { PropType.Pebble, Look.Bowled }, { PropType.Barrels, Look.Fly }, { PropType.MelonStall, Look.Splat }, { PropType.Laundry, Look.Sheet }, { PropType.Beehive, Look.Bonk },
                { PropType.ShopSign, Look.Bonk }, { PropType.GoatGate, Look.Butt }, { PropType.Cart, Look.Fly }, { PropType.Lantern, Look.Bonk },
            };
            foreach (ulong seed in new ulong[] { 1, 2026 })
                foreach (var (type, look) in looks.Select(k => (k.Key, k.Value)))
                {
                    var w = Morning(seed);
                    var p = Find(w, type);
                    int from = w.Ledger.Count;
                    Assert.IsTrue(Lift(w, p).ok, type.ToString());
                    var c = Standing(w, p)[0];
                    var r = Hit(w, p, c);
                    Assert.IsTrue(r.ok, type + ": " + r.message);
                    w.AdvanceTo(w.Time + 5 * SimTime.Minute);
                    var e = Since(w, from).FirstOrDefault(x => x.look == look && x.actors.Contains(c.id));
                    Assert.IsNotNull(e, $"{type} should have been a {look}: " + string.Join(", ", Since(w, from).Select(x => x.type + "/" + x.look)));
                    Assert.Greater(ScoreKeeper.Worth(e), 0, type + " scores");
                    Assert.IsTrue(e.roots.Length > 0 && w.Ledger.Get(e.roots[0]).IsIntervention, type + " goes back to the player");
                    // a toy that was taken by hand counts for the day's tasks and the wishes like one that was pushed
                    if (World.IsToy(type)) Assert.IsTrue(Since(w, from).Any(x => x.type == SimEventType.Prank && Today.ToyAt(w, x)?.type == type), type + " is a prank of its own");
                }
        }

        [Test]
        public void TheFirstGoalsAreForTheHands()
        {
            bool Reached(World v, string title) { var g = Challenges.Evaluate(v); return g.steps.First(x => x.text.StartsWith(title)).done; }
            var w = Morning(2026);
            Assert.IsFalse(Reached(w, "Cause your first"));
            var pebble = Pebble(w, 0);
            Lift(w, pebble);
            foreach (var c in Standing(w, pebble).Take(3).ToList()) Assert.IsTrue(Hit(w, pebble, c).ok);
            w.AdvanceTo(w.Time + 2 * SimTime.Minute);
            Assert.IsTrue(Reached(w, "Cause your first"));
            Assert.IsTrue(Reached(w, "Bowl three people over"));
            Assert.IsFalse(Reached(w, "Let the goats loose"));
            var gate = Find(w, PropType.GoatGate);
            Lift(w, gate);
            Assert.IsTrue(Hit(w, gate, Standing(w, gate)[0]).ok);
            Assert.IsTrue(Reached(w, "Let the goats loose"));
            Assert.IsFalse(Reached(w, "Grab"));
            foreach (var type in new[] { PropType.Barrels, PropType.ShopSign, PropType.MelonStall, PropType.Laundry })
            {
                var p = Find(w, type);
                Lift(w, p);
                Assert.IsTrue(Hit(w, p, Standing(w, p)[0]).ok, type.ToString());
            }
            Assert.IsTrue(Reached(w, "Grab"), "a pebble, the goats and four more are six");
        }

        [Test]
        public void AHardPushBowlsPeopleOverAndASoftOneTripsThem()
        {
            var w = Morning(2026);
            var pebble = Pebble(w, 1);
            Lift(w, pebble);
            var who = Standing(w, pebble);
            Assert.AreEqual(Look.Fall, w.Ledger.Get(Hit(w, pebble, who[0], 4).eventId).look);
            Assert.AreEqual(Look.Bowled, w.Ledger.Get(Hit(w, pebble, who[1], World.BowledSpeed + 1).eventId).look);
        }

        // ------------------------------------------------------------------ pieces

        [Test]
        public void WhatIsTakenIsGoneUntilSomebodyPutsItRight()
        {
            foreach (var type in new[] { PropType.Barrels, PropType.MelonStall, PropType.Laundry, PropType.Beehive, PropType.ShopSign })
            {
                var w = Morning(5);
                var p = Find(w, type);
                int all = World.Pieces(type);
                for (int i = 0; i < all; i++)
                {
                    Assert.AreEqual(i, World.Taken(p), type.ToString());
                    Assert.IsTrue(Lift(w, p).ok, $"{type} {i}");
                    w.AdvanceTo(w.Time + SimTime.Minute);
                }
                Assert.AreEqual(all, World.Taken(p), type.ToString());
                Assert.IsFalse(Lift(w, p).ok, type + " has no more to take");
                Assert.IsFalse(w.CanKnock(p), type + " is not there to be knocked over");
                w.AdvanceTo(w.Time + 6 * SimTime.Hour);
                Assert.AreEqual(0, p.state, type + " is put right again");
                Assert.IsTrue(w.Validate(PlayerInput.Nudge(p.id, p.pos)).ok, type.ToString());
            }
        }

        [Test]
        public void WhatSomethingElseHasBroughtDownCanBeTakenToo()
        {
            foreach (var type in new[] { PropType.Barrels, PropType.MelonStall, PropType.Beehive, PropType.ShopSign })
            {
                var w = Morning(5);
                var p = Find(w, type);
                Assert.IsTrue(w.Apply(PlayerInput.Nudge(p.id, p.pos)).ok, type.ToString());
                if (type == PropType.Barrels)
                {
                    w.AdvanceTo(w.Time + SimTime.Minute);
                    Assert.IsFalse(w.CanLift(p), "nobody gets hold of a barrel that is still rolling");
                }
                w.AdvanceTo(w.Time + 14 * SimTime.Minute);
                Assert.IsTrue(w.CanLift(p), type.ToString());
                int from = w.Ledger.Count;
                Assert.IsTrue(Lift(w, p).ok, type.ToString());
                Assert.IsTrue(World.IsInHand(p), type.ToString());
                Assert.AreEqual(World.Pieces(type), World.Taken(p), type + ": nothing is in its place any more");
                Assert.IsFalse(w.Runners.Any(r => r.kind == RunnerKind.Barrel), "what lies about is in the player's hands now");
                var who = Standing(w, p).First();
                Assert.IsTrue(Hit(w, p, who).ok, type.ToString());
                var fall = Since(w, from).First(e => e.actors.Contains(who.id) && !e.IsIntervention && e.roots.Length > 0);
                Assert.AreEqual(1, fall.roots.Length, type + " in the hand is an act of its own");
                Assert.GreaterOrEqual(fall.roots[0], from, type.ToString());
                w.AdvanceTo(w.Time + 8 * SimTime.Hour);
                Assert.AreEqual(0, p.state, type + " is put right again");
            }
        }

        [Test]
        public void AFixedThingIsPulledOnceAndThenRests()
        {
            var w = Morning(7);
            var bell = Find(w, PropType.ChapelBell);
            int from = w.Ledger.Count;
            Assert.IsTrue(Lift(w, bell).ok);
            Assert.IsFalse(Lift(w, bell).ok);
            w.AdvanceTo(w.Time + 10 * SimTime.Minute);
            Assert.IsTrue(Since(w, from).Any(e => e.look == Look.Bell && e.roots.Length > 0));
            var gate = Find(w, PropType.GoatGate);
            Assert.IsTrue(Lift(w, gate).ok);
            Assert.IsFalse(Lift(w, gate).ok);
            w.AdvanceTo(w.Time + 6 * SimTime.Hour);
            Assert.AreEqual(0, bell.state); Assert.AreEqual(0, gate.state);
        }

        // ------------------------------------------------------------------ what stays behind

        [Test]
        public void APebbleLeftOnTheRoadTripsSomebodyLater()
        {
            int tried = 0, fell = 0;
            foreach (ulong seed in new ulong[] { 3, 11, 2026, 4040 })
                for (int hour = 8; hour <= 16; hour += 2)
                {
                    var w = Morning(seed, hour + 0.5);
                    var pebble = Pebble(w, 0);
                    var to = w.SuggestNudgeTarget(pebble.id);
                    if (!w.SomeoneFor(pebble.id)) continue;
                    tried++;
                    int from = w.Ledger.Count;
                    Lift(w, pebble);
                    Assert.IsTrue(Rest(w, pebble, to).ok);
                    w.AdvanceTo(w.Time + SimTime.Hour);
                    var act = Since(w, from).FirstOrDefault(e => e.IsIntervention);
                    if (act != null && Since(w, from).Any(e => ScoreKeeper.IsFall(e) && e.roots.Contains(act.id))) fell++;
                }
            Assert.Greater(tried, 5);
            Assert.GreaterOrEqual(fell / (double)tried, 0.7, $"{fell} of {tried}");
        }

        [Test]
        public void AMelonOnTheRoadIsSlipperyAndGoesBackToThePlayer()
        {
            int burst = 0, fell = 0;
            foreach (ulong seed in new ulong[] { 1, 2, 3, 2026, 77 })
            {
                var w = Morning(seed, 11);
                var stall = Find(w, PropType.MelonStall);
                // right where somebody will be walking in a few minutes
                var soon = Copy(w); soon.AdvanceTo(w.Time + 5 * SimTime.Minute);
                var ways = soon.Citizens.Where(c => soon.IsAwakeOutside(c) && c.activity.kind == ActivityKind.Travel && c.AgeYears(soon.Time) >= 5).Select(c => soon.PositionNow(c)).Take(4).ToList();
                int from = w.Ledger.Count;
                foreach (var at in ways)
                {
                    burst++;
                    Assert.IsTrue(Lift(w, stall).ok);
                    Assert.IsTrue(Rest(w, stall, at).ok);
                }
                w.AdvanceTo(w.Time + 40 * SimTime.Minute);
                fell += Since(w, from).Count(e => ScoreKeeper.IsFall(e) && e.look == Look.Slip && e.roots.Length > 0);
            }
            Console.WriteLine($"{burst} melons in the way, {fell} on their backs");
            Assert.Greater(burst, 4, "people on their way");
            Assert.GreaterOrEqual(fell, burst / 2, $"people slip where melons have burst ({burst} of them)");
        }

        [Test]
        public void SomebodyWhoHasFoundAPebbleStepsOverIt()
        {
            int found = 0;
            foreach (ulong seed in new ulong[] { 1, 3, 2026, 77 })
            {
                var w = Morning(seed, 11);
                // right where somebody will be walking in a few minutes
                var soon = Copy(w); soon.AdvanceTo(w.Time + 5 * SimTime.Minute);
                var ways = soon.Citizens.Where(c => soon.IsAwakeOutside(c) && c.activity.kind == ActivityKind.Travel && c.AgeYears(soon.Time) >= 5).Select(c => soon.PositionNow(c)).Take(4).ToList();
                var left = new List<Prop>();
                int from = w.Ledger.Count;
                foreach (var at in ways)
                {
                    var pebble = w.Props.First(p => p.type == PropType.Pebble && !left.Contains(p));
                    if (!Lift(w, pebble).ok || !Rest(w, pebble, at).ok) continue;
                    left.Add(pebble);
                }
                w.AdvanceTo(w.Time + 4 * SimTime.Hour);
                foreach (var falls in Since(w, from).Where(e => e.type == SimEventType.Trip && e.roots.Length > 0).GroupBy(e => (who: e.actors[0], push: e.causes[0])))
                {
                    found++;
                    Assert.AreEqual(1, falls.Count(), $"village {seed}: {w.Citizens[falls.Key.who].Name} falls over the same pebble again and again");
                }
                w.AdvanceTo(At(2, 10));
                foreach (var p in left) Assert.Less(p.causeEventId, 0, "two days later everybody knows where it lies");
            }
            Console.WriteLine(found + " have found a pebble");
            Assert.Greater(found, 6);
        }

        [Test]
        public void TheHayCartBreaksOnAWallAndTheWellBreaksWithIt()
        {
            var w = Morning(2026);
            var cart = Find(w, PropType.Cart);
            Assert.IsTrue(Lift(w, cart).ok);
            Assert.IsTrue(Rest(w, cart, new Vec2(-3, 20)).ok, "it can be left anywhere");
            Assert.IsTrue(Lift(w, cart).ok, "and pushed on from there");
            int from = w.Ledger.Count;
            Assert.IsTrue(Rest(w, cart, VillageLayout.CartEnd, World.CrashSpeed + 3).ok);
            Assert.AreEqual(2, cart.state);
            Assert.IsTrue(Since(w, from).Any(e => e.type == SimEventType.WellBroken && e.roots.Length > 0), "the well is gone");
            Assert.IsFalse(Lift(w, cart).ok, "a wreck is not pushed");
        }

        [Test]
        public void ALanternDroppedAtNightBurns()
        {
            var w = Morning(2026, 20);
            var lantern = Find(w, PropType.Lantern);
            int from = w.Ledger.Count;
            Assert.IsTrue(Lift(w, lantern).ok);
            Assert.IsTrue(Rest(w, lantern, lantern.pos + new Vec2(2, 1)).ok);
            Assert.IsTrue(Since(w, from).Any(e => e.type == SimEventType.LanternFall && e.roots.Length > 0));
            var day = Morning(2026, 12);
            lantern = Find(day, PropType.Lantern);
            from = day.Ledger.Count;
            Lift(day, lantern); Rest(day, lantern, lantern.pos + new Vec2(2, 1));
            Assert.IsFalse(Since(day, from).Any(e => e.type == SimEventType.LanternFall), "by day it is cold");
        }

        [Test]
        public void NothingIsLeftInTheRiverAndNothingFlies()
        {
            var w = Morning(2026);
            var pebble = Pebble(w, 0);
            Assert.IsFalse(Rest(w, pebble, new Vec2(0, 5)).ok, "it lies still already");
            Lift(w, pebble);
            Assert.IsFalse(Rest(w, pebble, new Vec2(VillageLayout.RiverX(40), 40)).ok, "not in the river");
            Assert.IsFalse(Rest(w, pebble, new Vec2(9999, 0)).ok, "not at the end of the world");
            Assert.IsFalse(Rest(w, pebble, new Vec2(float.NaN, 0)).ok, "nor nowhere at all");
            var c = Standing(w, pebble)[0];
            Assert.IsFalse(w.Apply(PlayerInput.Hand(HandStep.Person, pebble.id, w.PositionNow(c) + new Vec2(40, 0), new Vec2(9, 0), c.id)).ok, "it has to be where they are");
            Assert.IsTrue(Rest(w, pebble, new Vec2(0, 5)).ok);
        }

        [Test]
        public void ChallengesHaveNoHands()
        {
            foreach (var s in ScenarioDef.All.Where(s => s.isChallenge))
            {
                var w = new World(s.fixedSeed != 0 ? s.fixedSeed : 7, s);
                w.AdvanceTo(At(0, 10));
                Assert.IsFalse(Lift(w, Pebble(w, 0)).ok, s.id);
            }
        }

        // ------------------------------------------------------------------ the light

        [Test]
        public void ALightLeadsSomebodyToSomebodyElse()
        {
            int tried = 0, met = 0;
            foreach (ulong seed in new ulong[] { 1, 2, 3, 2026, 77 })
            {
                var w = Morning(seed, 11);
                var c = w.Citizens.FirstOrDefault(x => w.Validate(PlayerInput.DistractCitizen(x.id)).ok && x.AgeYears(w.Time) >= 14);
                if (c == null) continue;
                Assert.IsFalse(w.Apply(PlayerInput.Hand(HandStep.Lead, c.id, new Vec2(0, 5))).ok, "nobody follows a light they haven't seen");
                var o = w.Citizens.Where(x => x != c && w.IsAwakeOutside(x) && x.AgeYears(w.Time) >= 14).OrderBy(x => Vec2.Distance(w.PositionNow(x), w.PositionNow(c))).First(x => Vec2.Distance(w.PositionNow(x), w.PositionNow(c)) > 12);
                tried++;
                int from = w.Ledger.Count, light = LightLeads(w, c, o);
                if (light < 0) continue;
                w.AdvanceTo(w.Time + 5 * SimTime.Minute);
                if (Since(w, from).Any(e => e.actors.Contains(c.id) && e.actors.Contains(o.id) && e.roots.Contains(light))) met++;
            }
            Assert.GreaterOrEqual(tried, 3);
            Assert.GreaterOrEqual(met, tried - 1, $"{met} of {tried} got talking");
        }

        // ------------------------------------------------------------------ miracles under the finger

        /// <summary>Where most people are, no further than this from each other.</summary>
        static Vec2 Crowd(World w, float radius, out int most, Vec2? notNear = null)
        {
            var best = new Vec2(0, 0); most = 0;
            foreach (var c in w.Citizens)
            {
                if (!w.IsAwakeOutside(c)) continue;
                var at = w.PositionNow(c);
                if (notNear.HasValue && Vec2.Distance(at, notNear.Value) < 16) continue;
                int n = w.Citizens.Count(o => w.IsAwakeOutside(o) && Vec2.Distance(w.PositionNow(o), at) < radius);
                if (n > most) { most = n; best = at; }
            }
            return best;
        }

        static int Begin(World w, PowerType p, Vec2 at)
        {
            var r = w.Apply(PlayerInput.Miracle(p, at, true));
            Assert.IsTrue(r.ok, r.message);
            return r.eventId;
        }

        /// <summary>The finger goes from one place to the other in so many seconds, and tells the village twice a second.</summary>
        static void Lead(World w, int act, Vec2 from, Vec2 to, float seconds, bool last = false)
        {
            int n = Mathf.CeilToInt(seconds * 2);
            for (int i = 1; i <= n; i++)
            {
                w.AdvanceTo(w.Time + 60);
                var at = from + (to - from) * (i / (float)n);
                var r = w.Apply(PlayerInput.Hand(HandStep.Steer, act, at, (to - from) * (1f / seconds), last && i == n ? 1 : -1));
                Assert.IsTrue(r.ok, r.message);
            }
        }

        [Test]
        public void TheRainOfFrogsGoesWhereTheFingerGoes()
        {
            int tried = 0, first = 0, second = 0;
            foreach (ulong seed in new ulong[] { 1, 2, 3, 2026, 77 })
            {
                var w = Morning(seed, 11);
                var a = Crowd(w, World.RainReach, out int here); var b = Crowd(w, World.RainReach, out int there, a);
                if (here < 2 || there < 2) continue;
                tried++;
                int from = w.Ledger.Count, act = Begin(w, PowerType.FrogRain, a);
                Assert.AreEqual(0, w.Reached(act), "the first frog is still in the air");
                w.AdvanceTo(w.Time + World.FrogsFall + 2);
                first += w.Reached(act);
                int was = w.Reached(act);
                Lead(w, act, a, b, 5, true);
                second += w.Reached(act) - was;
                Assert.IsTrue(Since(w, from).Where(e => e.look == Look.Frog || e.look == Look.Slip).All(e => e.roots.Contains(act)));
                Assert.AreEqual(1, Since(w, from).Count(e => e.IsIntervention), "however long the way, it is one act");
            }
            Assert.GreaterOrEqual(tried, 3);
            Assert.GreaterOrEqual(first, tried * 2, "people where it began");
            Assert.GreaterOrEqual(second, tried * 2, "and people where it was led to");
        }

        [Test]
        public void TheDanceGoesThroughTheVillageBehindTheFinger()
        {
            int tried = 0;
            foreach (ulong seed in new ulong[] { 1, 2, 3, 2026, 77 })
            {
                var w = Morning(seed, 12);
                var a = Crowd(w, World.DanceReach, out int here);
                if (here < 3 || Vec2.Distance(a, new Vec2(0, 5)) > 60) continue;
                tried++;
                var act = Begin(w, PowerType.DanceFever, a);
                int began = w.Reached(act);
                Assert.GreaterOrEqual(began, 2, $"{seed}: {here} people about");
                var side = a.x > 0 ? new Vec2(-1, 0) : new Vec2(1, 0);
                var to = a + side * 18;
                Lead(w, act, a, to, 6);
                Assert.GreaterOrEqual(w.Reached(act), began - 1, "nobody drops out");
                w.AdvanceTo(w.Time + 6 * SimTime.Minute);
                var line = w.Citizens.Where(c => w.IsDancing(c)).ToList();
                Assert.Less(line.Average(c => Vec2.Distance(w.PositionNow(c), to)), 14, $"{seed}: they have come along");
                Assert.IsTrue(line.Any(c => Vec2.Distance(w.PositionNow(c), to) < 4), $"{seed}: right up to the finger");
                foreach (var c in line) Assert.AreEqual(w.PositionNow(c).x > VillageLayout.RiverX(w.PositionNow(c).z), a.x > VillageLayout.RiverX(a.z), "nobody dances across the river");
                w.AdvanceTo(w.Time + 2 * SimTime.Hour);
                Assert.IsFalse(w.Citizens.Any(c => w.IsDancing(c)), "it comes to an end");
            }
            Assert.GreaterOrEqual(tried, 3);
        }

        [Test]
        public void EverybodyRunsAfterTheSilver()
        {
            int tried = 0, all = 0; string seen = "";
            foreach (ulong seed in new ulong[] { 1, 2, 3, 2026, 77 })
            {
                var w = Morning(seed, 11);
                var a = Crowd(w, 20, out int here);
                if (here < 4) continue;
                tried++;
                int from = w.Ledger.Count, act = Begin(w, PowerType.CoinShower, a);
                Assert.GreaterOrEqual(w.Reached(act), 3, $"{seed}: {here} people about");
                var to = a + (new Vec2(0, 5) - a).Normalized * 14;
                Lead(w, act, a, to, 5, true);
                w.AdvanceTo(w.Time + 8 * SimTime.Minute);
                // (a few of them have run into each other on the way, and lie about somewhere)
                int came = w.Citizens.Count(c => w.IsAwakeOutside(c) && Vec2.Distance(w.PositionNow(c), to) < 7);
                all += came; seen += $"{seed}: {here} about, {came} there; ";
                Assert.GreaterOrEqual(came, 2, $"{seed}: they are where it fell last");
                Assert.IsTrue(Since(w, from).Any(e => e.roots.Contains(act) && (ScoreKeeper.IsFall(e) || e.type == SimEventType.Quarrel || e.type == SimEventType.Meeting)), $"{seed}: and they fight over it");
            }
            Console.WriteLine(seen);
            Assert.GreaterOrEqual(tried, 3);
            Assert.GreaterOrEqual(all, tried * 4, seen);
        }

        [Test]
        public void TheHerdComesRunningAndFollowsTheFinger()
        {
            int tried = 0, hit = 0;
            foreach (ulong seed in new ulong[] { 1, 2, 3, 2026, 77 })
                foreach (var at in new[] { new Vec2(4, 6), new Vec2(20, 4), new Vec2(-14, 0) })
                {
                    var w = Morning(seed, 11);
                    tried++;
                    var input = PlayerInput.Miracle(PowerType.Stampede, at, true); input.dx = tried % 2 == 0 ? 1 : -1;
                    int act = w.Apply(input).eventId, now = w.Runners.Count;
                    List<Runner> Herd() => w.Runners.Where(r => w.ComesFrom(r.causeEventId, act)).ToList();
                    Assert.AreEqual(12, Herd().Count);
                    foreach (var r in Herd()) Assert.Greater(Vec2.Distance(w.RunnerPosition(r, w.Time), at), 7, "they come from outside the picture");
                    Lead(w, act, at, at, 5);
                    Assert.Less(Herd().Average(r => Vec2.Distance(w.RunnerPosition(r, w.Time), at)), 9, $"{seed}: they are there");
                    var to = at + new Vec2(at.x > 0 ? -16 : 16, 2);
                    Lead(w, act, at, to, 4);
                    Lead(w, act, to, to, 1.5f);
                    Assert.Less(Herd().Average(r => Vec2.Distance(w.RunnerPosition(r, w.Time), to)), 10, $"{seed}: they have come along");
                    Lead(w, act, to, to, 0.5f, true);
                    foreach (var r in Herd()) { var p = w.RunnerPosition(r, w.Time); Assert.IsFalse(Vec2.Distance(p, new Vec2(VillageLayout.RiverX(p.z), p.z)) < 5 && !VillageLayout.OnBridge(p), "sheep don't swim"); }
                    w.AdvanceTo(w.Time + 40 * SimTime.Minute);
                    Assert.IsTrue(Herd().All(r => r.done), "in the end they stand about");
                    hit += w.Reached(act);
                }
            Assert.Greater(hit, tried * 2, $"{hit} people in {tried} stampedes");
        }

        [Test]
        public void AMiracleCannotBeLedForEverNorByAnythingElse()
        {
            var w = Morning(2026, 11);
            var at = Crowd(w, 8, out _);
            PowerResult Steer(int act) => w.Apply(PlayerInput.Hand(HandStep.Steer, act, at));
            Assert.IsFalse(Steer(-1).ok); Assert.IsFalse(Steer(0).ok); Assert.IsFalse(Steer(99999).ok);
            Assert.IsFalse(Steer(w.Apply(PlayerInput.Miracle(PowerType.ShootingStar, at)).eventId).ok, "a star falls in one place");
            int rain = Begin(w, PowerType.FrogRain, at);
            Assert.IsTrue(Steer(rain).ok);
            w.AdvanceTo(w.Time + World.LedFor(PowerType.FrogRain) + 60);
            Assert.IsFalse(Steer(rain).ok, "it is over");
        }

        // ------------------------------------------------------------------ history

        [Test]
        public void AHistoryFullOfThrowsIsLivedAgainExactly()
        {
            var t = new Timeline(2026, ScenarioDef.Sandbox);
            var r = new System.Random(5);
            int done = 0;
            for (double h = 8; h < 20; h += 0.4)
            {
                t.AdvanceTo(At(0, h));
                var w = t.World;
                foreach (var p in w.Props.Where(p => w.CanLift(p)).OrderBy(_ => r.Next()).Take(3).ToList())
                {
                    if (!t.Act(PlayerInput.Hand(HandStep.Lift, p.id, p.pos)).ok) continue;
                    done++;
                    foreach (var c in Standing(w, p).Take(2)) if (t.Act(PlayerInput.Hand(HandStep.Person, p.id, w.PositionNow(c), new Vec2(3 + r.Next(15), 1), c.id)).ok) done++;
                    var toy = w.Props.FirstOrDefault(x => x != p && w.CanKnock(x) && Vec2.Distance(x.pos, p.pos) < 40);
                    if (toy != null && r.Next(3) == 0 && World.IsInHand(p)) t.Act(PlayerInput.Hand(HandStep.Thing, p.id, toy.pos, new Vec2(9, 0), toy.id));
                    if (World.IsInHand(p)) t.Act(PlayerInput.Hand(HandStep.Rest, p.id, new Vec2(r.Next(-30, 40), r.Next(-20, 30)), new Vec2(r.Next(12), 0)));
                }
                // and now and then a miracle is led about in the middle of it
                if (r.Next(4) != 0) continue;
                var power = new[] { PowerType.FrogRain, PowerType.CoinShower, PowerType.DanceFever, PowerType.Stampede }[r.Next(4)];
                var at = new Vec2(r.Next(-20, 30), r.Next(-10, 25));
                int act = t.Act(PlayerInput.Miracle(power, at, true)).eventId;
                for (int i = 0; i < 8; i++)
                {
                    t.AdvanceTo(t.World.Time + 50);
                    at += new Vec2(r.Next(-4, 5), r.Next(-4, 5));
                    if (t.Act(PlayerInput.Hand(HandStep.Steer, act, at, new Vec2(2, 1), i == 7 ? 1 : -1)).ok) done++;
                }
            }
            Assert.Greater(done, 120);
            t.AdvanceTo(At(2, 9));
            var save = t.ToSave();
            Assert.IsTrue(Timeline.FromSave(save).VerifyHash(save), "lived again from the start");
            Assert.IsTrue(Timeline.FromSave(save, t.Now().Data).VerifyHash(save), "opened from its world file");
            // and nobody and nothing is stuck in what happened: a pebble may still trip somebody two days later, but they get up again
            foreach (var p in t.World.Props) Assert.IsFalse(World.IsInHand(p), p.label + " still hangs in the air");
            var up = new HashSet<int>();
            for (int i = 0; i < 6; i++)
            {
                foreach (var c in t.World.Citizens) { if (!t.World.IsDown(c)) up.Add(c.id); Assert.IsFalse(t.World.IsDancing(c) || t.World.CanLead(c), c.Name); }
                t.AdvanceTo(t.World.Time + 15 * SimTime.Minute);
            }
            foreach (var c in t.World.Citizens) if (c.IsActive) Assert.IsTrue(up.Contains(c.id), c.Name + " doesn't get up again");
        }

        [Test]
        public void ThePickedFirstPushGoesAsWellByHand()
        {
            foreach (var (seed, minute, fell) in Opening.Picked)
            {
                var w = new World(seed, ScenarioDef.Sandbox);
                w.AdvanceTo(minute * SimTime.Minute);
                var barrels = Opening.Barrels(w);
                var pebble = w.Props.Where(p => p.type == PropType.Pebble).OrderBy(p => Vec2.Distance(p.pos, barrels.pos)).First();
                Assert.Less(Vec2.Distance(pebble.pos, barrels.pos), 12, "a pebble lies close by");
                int from = w.Ledger.Count;
                Assert.IsTrue(Lift(w, pebble).ok);
                Assert.IsTrue(w.Apply(PlayerInput.Hand(HandStep.Thing, pebble.id, barrels.pos, new Vec2(-5, 1), barrels.id)).ok);
                Rest(w, pebble, barrels.pos + new Vec2(2, 0));
                w.AdvanceTo(w.Time + 12 * SimTime.Minute);
                int down = Since(w, from).Count(ScoreKeeper.IsFall);
                Assert.GreaterOrEqual(down, fell - 2, $"village {seed}: {down} down, {fell} when it was tried out");
            }
        }

        // ------------------------------------------------------------------ how things move

        static Met Run(Roller r, Body b, float seconds, Action<Body> each = null)
        {
            var met = Met.Nothing;
            for (float t = 0; t < seconds && !b.still; t += 1 / 60f) { met |= r.Tick(b, 1 / 60f); each?.Invoke(b); }
            return met;
        }

        static bool Inside(World w, Vector3 at, float room)
        {
            foreach (var b in w.Buildings)
            {
                if (!World.IsWall(b) || b.type == BuildingType.Market) continue;
                float dx = at.x - b.pos.x, dz = at.z - b.pos.z, cs = Mathf.Cos(b.rotation), sn = Mathf.Sin(b.rotation);
                if (Mathf.Abs(dx * cs + dz * sn) < b.size.x / 2 - room && Mathf.Abs(-dx * sn + dz * cs) < b.size.z / 2 - room) return true;
            }
            return false;
        }

        /// <summary>Between the stalls of the market: a pebble on the ground stops at the counters, a step away from a finger there.</summary>
        static bool AmongCounters(World w, Vector3 at)
        {
            var b = w.Buildings.First(m => m.type == BuildingType.Market);
            float dx = at.x - b.pos.x, dz = at.z - b.pos.z, cs = Mathf.Cos(b.rotation), sn = Mathf.Sin(b.rotation);
            return Mathf.Abs(dx * cs + dz * sn) < b.size.x / 2 && Mathf.Abs(-dx * sn + dz * cs) < b.size.z / 2;
        }

        /// <summary>Every house as high as six metres, with narrow eaves.</summary>
        static Func<Vector3, float> Roofs(World w) => p =>
        {
            foreach (var b in w.Buildings)
            {
                if (!World.IsWall(b) || b.type == BuildingType.Market) continue;
                float dx = p.x - b.pos.x, dz = p.z - b.pos.z, cs = Mathf.Cos(b.rotation), sn = Mathf.Sin(b.rotation);
                if (Mathf.Abs(dx * cs + dz * sn) < b.size.x / 2 + 0.15f && Mathf.Abs(-dx * sn + dz * cs) < b.size.z / 2 + 0.15f) return TerrainBuilder.Height(b.pos.x, b.pos.z) + 6;
            }
            return float.MinValue;
        };

        /// <summary>In a house, and not over it.</summary>
        static bool Within(World w, Func<Vector3, float> roofs, Vector3 at) => Inside(w, at, 0.25f) && at.y < roofs(at) - 0.4f;

        [Test]
        public void AFlickSendsAPebbleFarAndItComesToRest()
        {
            var w = Morning(2026);
            var r = new Roller(w);
            float best = 0;
            for (int i = 0; i < 24; i++)
            {
                float a = i * Mathf.PI / 12;
                var b = new Body(LooseKind.Pebble, TerrainBuilder.Ground(-8, -2.6f) + Vector3.up * 0.34f);
                Roller.Release(b, new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 45);
                Run(r, b, 40, x => Assert.IsFalse(x.at.y < 6 && Inside(w, x.at, 0.25f), $"in a house at {x.at}, thrown towards {i * 15} degrees"));
                Assert.IsTrue(b.still, "it lies still in the end");
                Assert.IsFalse(Roller.IsWater(b.at.x, b.at.z), "on dry land");
                best = Mathf.Max(best, b.gone);
            }
            Assert.Greater(best, 28, "metres");
        }

        [Test]
        public void AFingerTakesAPebbleRightAcrossTheVillage()
        {
            var w = Morning(2026);
            var roofs = Roofs(w);
            var r = new Roller(w, roofs);
            var b = new Body(LooseKind.Pebble, TerrainBuilder.Ground(-60, 2) + Vector3.up * 0.34f) { held = true };
            // from the oak to beyond the river: straight over the granary, past the houses, over the bridge
            var way = new[] { new Vector2(-60, 2), new Vector2(-30, 1), new Vector2(-8, -1), new Vector2(8, 1.5f), new Vector2(30, 1), new Vector2(46, 0), new Vector2(75, 0), new Vector2(95, 0) };
            float gone = 0;
            for (int i = 0; i + 1 < way.Length; i++)
                for (float u = 0; u < 1; u += 1 / 120f)
                {
                    var to = Vector2.Lerp(way[i], way[i + 1], u);
                    b.goal = TerrainBuilder.Ground(to.x, to.y);
                    var was = b.at;
                    r.Tick(b, 1 / 60f);
                    gone += (b.at - was).magnitude;
                    Assert.IsFalse(Within(w, roofs, b.at), $"in a house at {b.at}");
                    Assert.Less(Vector2.Distance(new Vector2(b.at.x, b.at.z), to), 9, $"it lags behind at {b.at}");
                }
            for (int i = 0; i < 90; i++) r.Tick(b, 1 / 60f);
            Assert.Greater(b.at.x, 90, "it has come along all the way");
            Assert.Greater(gone, 150);
        }

        [Test]
        public void AFingerThatIsPastAHouseTakesWhatItHoldsAlong()
        {
            var w = Morning(2026);
            var roofs = Roofs(w);
            var r = new Roller(w, roofs);
            int tried = 0;
            // (the market too: how high it is nobody can say between two of its stalls, and its counters are in the way all the same)
            foreach (var house in w.Buildings.Where(b => World.IsWall(b) && b.pos.x < 40 && Vec2.Distance(b.pos, new Vec2(0, 0)) < 45))
                foreach (var kind in new[] { LooseKind.Pebble, LooseKind.Barrel, LooseKind.Melon })
                    foreach (var (x, z) in new[] { (0f, 1f), (0f, -1f), (1f, 0f), (-1f, 0f) })
                    {
                        // from close before one wall to well behind the one opposite, so quickly that the finger is there at once
                        var make = Make.Of(kind);
                        Vector3 from = Beside(house, x * (house.size.x / 2 + 1.5f), z * (house.size.z / 2 + 1.5f)), to = Beside(house, -x * (house.size.x / 2 + 5), -z * (house.size.z / 2 + 5));
                        if (Inside(w, from, -0.6f) || Inside(w, to, -0.6f) || AmongCounters(w, to) || Roller.IsWater(to.x, to.z)) continue;
                        tried++;
                        var b = new Body(kind, from + Vector3.up * (make.carry + make.radius)) { held = true, goal = to };
                        for (int i = 0; i < 110; i++) { r.Tick(b, 1 / 60f); if (make.carry <= 0) Assert.IsFalse(Within(w, roofs, b.at), $"{kind} in the {house.type} at {b.at}"); }
                        Assert.Less(Vector2.Distance(new Vector2(b.at.x, b.at.z), new Vector2(to.x, to.z)), 0.8f, $"{kind} is left behind at the {house.type}, at {b.at}");
                    }
            Assert.Greater(tried, 40);
            // the hay cart is no pebble: it stays where it is, on the ground
            var (cottage, _) = Porch(w);
            var cart = new Body(LooseKind.Cart, Beside(cottage, 0, cottage.size.z / 2 + 3) + Vector3.up * 1.25f) { held = true, goal = Beside(cottage, 0, -cottage.size.z / 2 - 5) };
            for (int i = 0; i < 110; i++) { r.Tick(cart, 1 / 60f); Assert.Less(cart.at.y - TerrainBuilder.Height(cart.at.x, cart.at.z), 2f, "the cart stays on the ground"); }
        }

        /// <summary>A house, and how high it is where it stands: six metres, with a porch of three metres before its door side.</summary>
        static (Building house, Func<Vector3, float> top) Porch(World w)
        {
            var house = w.Buildings.First(b => b.type == BuildingType.House && World.IsWall(b) && b.pos.x < 40);
            float ground = TerrainBuilder.Height(house.pos.x, house.pos.z);
            float cs = Mathf.Cos(house.rotation), sn = Mathf.Sin(house.rotation);
            return (house, p =>
            {
                float dx = p.x - house.pos.x, dz = p.z - house.pos.z, lx = dx * cs + dz * sn, lz = -dx * sn + dz * cs;
                if (Mathf.Abs(lx) < house.size.x / 2 + 0.3f && Mathf.Abs(lz) < house.size.z / 2 + 0.3f) return ground + 6;
                return Mathf.Abs(lx) < house.size.x / 2 && Mathf.Abs(lz) < house.size.z / 2 + 2.5f ? ground + 3.2f : float.MinValue;
            });
        }

        static Vector3 Beside(Building house, float x, float z)
        {
            float cs = Mathf.Cos(house.rotation), sn = Mathf.Sin(house.rotation);
            return TerrainBuilder.Ground(house.pos.x + x * cs - z * sn, house.pos.z + x * sn + z * cs);
        }

        [Test]
        public void WhatIsHeldStaysAtTheFingerAlsoOverAHouse()
        {
            var w = Morning(2026);
            var (house, top) = Porch(w);
            var r = new Roller(w, top);
            foreach (var kind in new[] { LooseKind.Lantern, LooseKind.Melon, LooseKind.Pebble, LooseKind.Barrel })
            {
                var make = Make.Of(kind);
                var start = Beside(house, 0, house.size.z / 2 + 6);
                var b = new Body(kind, start + Vector3.up * (make.carry + make.radius)) { held = true };
                // under the porch: it stays under it
                b.goal = Beside(house, 0, house.size.z / 2 + 1.3f);
                for (int i = 0; i < 90; i++) r.Tick(b, 1 / 60f);
                Assert.Less(Vector2.Distance(new Vector2(b.at.x, b.at.z), new Vector2(b.goal.x, b.goal.z)), 0.4f, $"{kind}: at the finger under the porch");
                Assert.Less(b.at.y, top(b.at), $"{kind}: and not on top of the porch");
                // the finger is on the roof: so is it
                b.goal = Beside(house, 0, 0); b.over = top(b.goal) + make.radius + 0.1f;
                for (int i = 0; i < 90; i++) r.Tick(b, 1 / 60f);
                Assert.Less(Vector2.Distance(new Vector2(b.at.x, b.at.z), new Vector2(b.goal.x, b.goal.z)), 0.4f, $"{kind}: at the finger over the roof");
                Assert.Greater(b.at.y, top(b.at), $"{kind}: over it, and not in it");
                // and down again on the other side
                b.goal = Beside(house, 0, -house.size.z / 2 - 6); b.over = float.MinValue;
                for (int i = 0; i < 120; i++) r.Tick(b, 1 / 60f);
                Assert.Less(Vector2.Distance(new Vector2(b.at.x, b.at.z), new Vector2(b.goal.x, b.goal.z)), 0.4f, $"{kind}: at the finger behind the house");
                Assert.Less(b.at.y - TerrainBuilder.Height(b.at.x, b.at.z), make.carry + make.radius + 0.3f, $"{kind}: as high as it is always carried");
            }
        }

        [Test]
        public void WhatIsLetGoOnARoofComesDownBesideTheHouse()
        {
            var w = Morning(2026);
            var (house, top) = Porch(w);
            var r = new Roller(w, top);
            foreach (var kind in new[] { LooseKind.Pebble, LooseKind.Barrel, LooseKind.Sign, LooseKind.Cloth, LooseKind.Trinket })
                foreach (var (x, z) in new[] { (0f, 0f), (0.3f, 0.2f), (-0.25f, 0.4f) })
                {
                    var at = Beside(house, x * house.size.x, z * house.size.z);
                    var b = new Body(kind, new Vector3(at.x, top(at) + Make.Of(kind).radius + 0.1f, at.z)) { held = true };
                    Roller.Release(b, Vector3.zero);
                    var met = Run(r, b, 30);
                    Assert.IsTrue((met & Met.Roof) != 0, $"{kind}: it lands on the roof first");
                    Assert.IsTrue(b.still, $"{kind} still moves, at {b.at}");
                    Assert.IsFalse(Inside(w, b.at, 0.1f), $"{kind} lies in the house, at {b.at}");
                    Assert.Less(b.at.y - TerrainBuilder.Height(b.at.x, b.at.z), 1f, $"{kind} lies on the ground");
                }
        }

        [Test]
        public void LooseThingsKnockEachOtherAwayLikeMarbles()
        {
            Body Lies(LooseKind kind, float x) => new Body(kind, new Vector3(x, Make.Of(kind).radius, 0)) { still = true };
            foreach (var (one, other) in new[] { (LooseKind.Pebble, LooseKind.Pebble), (LooseKind.Pebble, LooseKind.Barrel), (LooseKind.Barrel, LooseKind.Pebble), (LooseKind.Barrel, LooseKind.Barrel) })
            {
                string who = $"{one} into {other}";
                var a = Lies(one, 0); a.still = false; a.v = new Vector3(10, 0, 0);
                var b = Lies(other, a.Make.radius + Make.Of(other).radius - 0.1f);
                float before = a.v.x * a.Make.heavy;
                Assert.AreEqual(10, Roller.Clash(a, b), 0.01f, who);
                Assert.IsFalse(b.still, who); Assert.Greater(b.v.x, 3, who); Assert.Less(a.v.x, 8, who);
                Assert.AreEqual(before, a.v.x * a.Make.heavy + b.v.x * b.Make.heavy, 0.01f, who + ": no push comes from nowhere");
                Assert.IsFalse(b.flying, who + ": on the ground they stay on the ground");
                Assert.AreEqual(0, Roller.Clash(a, b), who + ": they are parting");
            }
            // what is held shoves everything out of its way
            var hand = Lies(LooseKind.Pebble, 0); hand.still = false; hand.held = true; hand.v = new Vector3(6, 0, 0);
            var barrel = Lies(LooseKind.Barrel, 0.7f);
            Roller.Clash(hand, barrel);
            Assert.AreEqual(6, hand.v.x, 0.001f); Assert.Greater(barrel.v.x, 6);
            Assert.GreaterOrEqual(barrel.at.x - hand.at.x, hand.Make.radius + barrel.Make.radius - 0.05f, "they don't stick in one another");
        }

        [Test]
        public void EverythingLooseComesToRestSomewhereSensible()
        {
            var w = Morning(77);
            var r = new Roller(w);
            var random = new System.Random(3);
            foreach (LooseKind kind in Enum.GetValues(typeof(LooseKind)))
                for (int i = 0; i < 40; i++)
                {
                    var at = new Vec2(random.Next(-40, 62), random.Next(-35, 45));
                    var from = TerrainBuilder.Ground(at.x, at.z) + Vector3.up * (0.4f + Make.Of(kind).carry);
                    if (Inside(w, from, -1.4f) || Roller.IsWater(from.x, from.z)) continue;
                    var b = new Body(kind, from);
                    float a = (float)(random.NextDouble() * Math.PI * 2);
                    Roller.Release(b, new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * random.Next(3, 60));
                    var met = Run(r, b, 45);
                    if (b.Make.breaks) { Assert.IsTrue(b.still || (met & (Met.Ground | Met.Wall | Met.Tree | Met.Roof | Met.Water)) != 0, $"{kind} {i} is still in the air"); continue; }
                    Assert.IsTrue(b.still, $"{kind} {i} still moves after 45 seconds, at {b.at} with {b.v}");
                    Assert.IsFalse(Inside(w, b.at, 0.4f) && b.at.y < TerrainBuilder.Height(b.at.x, b.at.z) + 1.5f, $"{kind} {i} lies in a house, at {b.at}");
                    Assert.IsFalse(float.IsNaN(b.at.x + b.at.y + b.at.z));
                }
        }

        [Test]
        public void APebbleSkipsOverTheRiverWhenItIsFast()
        {
            var w = Morning(2026);
            var r = new Roller(w);
            int most = 0;
            foreach (float z in new[] { 20f, 30f, -14f, -24f })
                foreach (float speed in new[] { 30f, 60f, 90f })
                {
                    float x = VillageLayout.RiverX(z) - VillageLayout.RiverHalfWidth - 6;
                    var b = new Body(LooseKind.Pebble, TerrainBuilder.Ground(x, z) + Vector3.up * 0.34f);
                    Roller.Release(b, new Vector3(1, 0, 0.35f).normalized * speed);
                    Run(r, b, 40);
                    Assert.IsTrue(b.still);
                    Assert.IsFalse(Roller.IsWater(b.at.x, b.at.z), "it is dry again in the end");
                    most = Mathf.Max(most, b.skips);
                }
            Assert.Greater(most, 0, "it skips at least once");
        }
    }
}
