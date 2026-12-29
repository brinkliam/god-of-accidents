using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using GOA.Game;
using GOA.Sim;
using NUnit.Framework;
using static GOA.Tests.SimTestUtil;

namespace GOA.Tests
{
    /// <summary>
    /// A saved world must come back exactly, and going back in time must give exactly the history that happened:
    /// Continue, Replay, Branch and Glimpse all rest on this.
    /// </summary>
    public class SnapshotTests
    {
        /// <summary>A history with every power in it, stopped at an awkward moment.</summary>
        static Timeline Busy(ulong seed, string scenario, int days, double hour)
        {
            var t = new Timeline(seed, ScenarioDef.Get(scenario));
            t.AdvanceTo(At(1, 8));
            t.Act(PlayerInput.Nudge(Pebble(t.World, 0).id, new Vec2(35, 0.2f)));
            t.AdvanceTo(At(1, 15));
            var someone = t.World.Citizens.FirstOrDefault(c => !c.offMapResident && t.World.IsAwakeOutside(c));
            if (someone != null) t.Act(PlayerInput.DistractCitizen(someone.id));
            t.AdvanceTo(At(2, 10));
            t.Act(PlayerInput.DropAt(new Vec2(4, 6)));
            t.AdvanceTo(At(3, 19));
            t.Act(PlayerInput.Nudge(Find(t.World, PropType.Lantern).id, default));
            t.AdvanceTo(At(3, 19.2));
            t.Act(PlayerInput.GustAt(new Vec2(-14, -12), new Vec2(-0.5f, -0.8f)));
            t.AdvanceTo(At(5, 9));
            t.Act(PlayerInput.Grant(4));
            t.Act(PlayerInput.Nudge(Find(t.World, PropType.Cart).id, default));
            t.AdvanceTo(At(days, hour));
            return t;
        }

        [TestCase(2026UL, "sandbox", 3, 19.4)]          // a fire and a gust under way
        [TestCase(2026UL, "sandbox", 16, 13.37)]
        [TestCase(77UL, "sandbox", 40, 8.5)]
        [TestCase(1207UL, "forgotten_genius", 12, 15.1)]
        [TestCase(56UL, "rush", 6, 12.9)]
        public void EveryFieldSurvivesASave(ulong seed, string scenario, int days, double hour)
        {
            var w = Busy(seed, scenario, days, hour).World;
            var back = World.FromSnapshot(w.ToSnapshot());
            Same(w, back, "world");
            Assert.AreEqual(w.StateHash(), back.StateHash());
            back.AdvanceTo(w.Time + 9 * SimTime.Day);
            w.AdvanceTo(w.Time + 9 * SimTime.Day);
            Assert.AreEqual(w.StateHash(), back.StateHash(), "both must live the same future");
        }

        /// <summary>Barrels rolling, bees out, frogs on the ground and people face down in the lane: saved in the middle of it.</summary>
        [TestCase(2)]
        [TestCase(9)]
        [TestCase(21)]
        public void MischiefInFullSwingSurvivesASave(int minutes)
        {
            var t = new Timeline(2026, ScenarioDef.Sandbox);
            t.AdvanceTo(At(1, 9.5));
            foreach (var type in new[] { PropType.Barrels, PropType.Beehive, PropType.GoatGate, PropType.MelonStall, PropType.Laundry })
            {
                t.Act(PlayerInput.Grant(8));
                var toy = Find(t.World, type);
                Assert.IsTrue(t.Act(PlayerInput.Nudge(toy.id, toy.pos)).ok);
            }
            Assert.IsTrue(t.Act(PlayerInput.Miracle(PowerType.FrogRain, new Vec2(4, 2))).ok);
            Assert.IsTrue(t.Act(PlayerInput.Miracle(PowerType.Stampede, new Vec2(4, 2))).ok);
            Assert.IsTrue(t.Act(PlayerInput.Miracle(PowerType.CoinShower, new Vec2(-4, 6))).ok);
            t.AdvanceTo(t.World.Time + minutes * SimTime.Minute);
            var back = World.FromSnapshot(t.World.ToSnapshot());
            Same(t.World, back, "world");
            back.AdvanceTo(back.Time + 3 * SimTime.Day);
            t.AdvanceTo(t.World.Time + 3 * SimTime.Day);
            Assert.AreEqual(t.World.StateHash(), back.StateHash(), "both must live the same future");
            var save = t.ToSave();
            Assert.IsTrue(Timeline.FromSave(save).VerifyHash(save), "and the whole of it can be lived again");
        }

        [Test]
        public void DamagedWorldsAreRefusedNotLoadedWrong()
        {
            var data = Busy(5, "sandbox", 6, 12).World.ToSnapshot();
            foreach (int at in new[] { 0, 9, data.Length / 3, data.Length / 2, data.Length - 1 })
            {
                var bad = (byte[])data.Clone(); bad[at] ^= 0x10;
                Assert.Throws<FormatException>(() => World.FromSnapshot(bad), "byte " + at);
            }
            Assert.Throws<FormatException>(() => World.FromSnapshot(data.Take(data.Length / 2).ToArray()));
            Assert.Throws<FormatException>(() => World.FromSnapshot(new byte[0]));
        }

        [Test]
        public void ContinueUsesTheSavedWorldInsteadOfLivingEveryDayAgain()
        {
            var t = Busy(31, "sandbox", 25, 11);
            var world = t.Now().Data;
            var save = t.ToSave();
            int steps = 0;
            Timeline back = null;
            foreach (var _ in Timeline.FromSaveSteps(save, world, x => back = x)) steps++;
            Assert.LessOrEqual(steps, 1, "a save with its world file needs no replay");
            Assert.IsTrue(back.VerifyHash(save));
            Assert.AreEqual(t.Inputs.Count, back.Inputs.Count);

            // an act after the world file was written is played on top of it
            t.AdvanceTo(At(25, 12));
            t.Act(PlayerInput.Nudge(Pebble(t.World, 1).id, new Vec2(-8, -0.1f)));
            t.AdvanceTo(At(26, 9));
            var later = t.ToSave();
            later.worldTime = save.worldTime; later.worldInputs = save.worldInputs;
            back = Timeline.FromSave(later, world);
            Assert.IsTrue(back.VerifyHash(later));

            // a missing or damaged world file falls back to living it again, with the same result
            var bad = (byte[])world.Clone(); bad[bad.Length / 2] ^= 1;
            Assert.IsTrue(Timeline.FromSave(save, bad).VerifyHash(save));
            Assert.IsTrue(Timeline.FromSave(save, null).VerifyHash(save));
        }

        [Test]
        public void GoingBackFromKeptMomentsGivesTheSameHistory()
        {
            var t = new Timeline(404, ScenarioDef.Sandbox);
            for (int d = 1; d <= 24; d++)
            {
                t.AdvanceTo(At(d, 14));
                if (d % 3 == 0) t.Act(PlayerInput.Nudge(Pebble(t.World, d % 8).id, Pebble(t.World, d % 8).pos + new Vec2(1.5f, 0.5f)));
                if (d % 2 == 0) t.KeepMoment();
            }
            Assert.LessOrEqual(t.Moments.Count, 10, "only a handful are kept");
            Assert.GreaterOrEqual(t.Moments.Count, 5);
            foreach (int d in new[] { 2, 9, 15, 23 })
            {
                long at = At(d, 16);
                var kept = t.InputsBefore(at);
                var again = t.Again(kept, at);
                if (d > 9) Assert.Greater(again.World.Time, World.StartTime, "it should start from a kept moment");
                Assert.AreEqual(Timeline.Replay(t.Seed, t.Scenario, kept, at).StateHash(), again.Finish().StateHash(), "day " + d);
                var branch = t.Branch(at, "b");
                Assert.AreEqual(kept.Count, branch.Inputs.Count);
                foreach (var i in branch.Inputs) Assert.Less(i.time, at);
            }
            // the same history without one of its acts must not start from a moment that already contains that act
            var without = new List<PlayerInput>(t.Inputs); without.RemoveAt(2);
            Assert.AreEqual(Timeline.Replay(t.Seed, t.Scenario, without, t.World.Time).StateHash(), t.Again(without, t.World.Time).Finish().StateHash());
        }

        [Test]
        public void ACloneIsExactAndSeparate()
        {
            var t = Busy(12, "sandbox", 7, 10);
            ulong before = t.World.StateHash();
            var copy = t.CloneWorld();
            Assert.AreEqual(before, copy.StateHash());
            copy.AdvanceTo(copy.Time + 5 * SimTime.Day);
            Assert.AreEqual(before, t.World.StateHash(), "looking ahead must not touch the real world");
        }

        // ------------------------------------------------------------------ files

        static string TempDir()
        {
            var d = Path.Combine(Path.GetTempPath(), "goa-save-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(d);
            return d;
        }

        static SaveFile SaveOf(Timeline t) { var f = new SaveFile(); f.timelines.Add(t.ToSave()); return f; }

        [Test]
        public void AnInterruptedSaveNeverLosesTheVillage()
        {
            var dir = TempDir();
            try
            {
                var store = new SaveStore(dir);
                Assert.IsFalse(store.Exists);
                Assert.IsNull(store.Read());
                var t = new Timeline(9, ScenarioDef.Sandbox);
                int generation = 0;
                for (int d = 1; d <= 5; d++)
                {
                    t.AdvanceTo(At(d, 10));
                    var f = SaveOf(t);
                    store.Write(f, new[] { t.Now().Data }, generation);
                    generation = f.generation;
                }
                Assert.LessOrEqual(Directory.GetFiles(dir, "goa_world_*").Length, 2, "old world files are cleared away");
                var now = store.Read();
                Assert.IsTrue(Timeline.FromSave(now.timelines[0], store.ReadWorld(now.timelines[0].worldFile)).VerifyHash(now.timelines[0]));

                // the file is cut off halfway: yesterday's save comes back, with its own world file
                File.WriteAllText(Path.Combine(dir, "goa_save.json"), "{\"version\":1,\"timel");
                var older = store.Read();
                Assert.AreEqual(At(4, 10), older.timelines[0].time);
                Assert.AreEqual(1, Timeline.FromSaveSteps(older.timelines[0], store.ReadWorld(older.timelines[0].worldFile), _ => { }).Count());
            }
            finally { Directory.Delete(dir, true); }
        }

        static void Keep(WorldShelf shelf, string place, Timeline t, DateTime when)
        {
            var f = SaveOf(t);
            f.savedAtUtc = when.ToString("o");
            f.people = t.World.Population;
            f.over = Challenges.Evaluate(t.World).state == ChallengeState.Failed;
            shelf.At(place).Write(f, new[] { t.Now().Data }, shelf.At(place).Generation);
            shelf.Changed();
        }

        [Test]
        public void AChallengeNeverTakesThePlaceOfTheVillage()
        {
            var dir = TempDir();
            try
            {
                var shelf = new WorldShelf(dir);
                Assert.IsNull(shelf.Latest);
                var home = new Timeline(9, ScenarioDef.Sandbox); home.AdvanceTo(At(3, 10));
                Assert.AreEqual("", shelf.PlaceFor(ScenarioDef.Sandbox), "where older versions of the game saved");
                Keep(shelf, "", home, new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));
                foreach (var sc in ScenarioDef.All.Where(s => s.isChallenge || s.isBonus))
                {
                    var t = new Timeline(sc.fixedSeed, sc); t.AdvanceTo(At(1, 9));
                    Keep(shelf, shelf.PlaceFor(sc), t, new DateTime(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc));
                    Assert.AreEqual(sc.id, shelf.Of(sc).scenario.id);
                }
                // Continue is about the village, however many challenges were tried since
                Assert.AreEqual("", shelf.Latest.place);
                Assert.AreEqual(At(3, 10), shelf.Latest.time);
                Assert.AreEqual(home.World.Population, shelf.Latest.people);
                var f = shelf.At("").Read();
                Assert.IsTrue(Timeline.FromSave(f.timelines[0], shelf.At("").ReadWorld(f.timelines[0].worldFile)).VerifyHash(f.timelines[0]));
                // the same when the game is started afresh
                Assert.AreEqual(ScenarioDef.All.Count(WorldShelf.Keeps), new WorldShelf(dir).All.Count);
            }
            finally { Directory.Delete(dir, true); }
        }

        [Test]
        public void ThereIsRoomForThreeVillages()
        {
            var dir = TempDir();
            try
            {
                var shelf = new WorldShelf(dir);
                var places = new List<string>();
                for (int i = 0; i < WorldShelf.Room; i++)
                {
                    Assert.IsFalse(shelf.Full);
                    string place = shelf.PlaceFor(ScenarioDef.Sandbox);
                    Assert.IsFalse(places.Contains(place), "a new village takes an empty place");
                    places.Add(place);
                    var t = new Timeline((ulong)(20 + i), ScenarioDef.Sandbox); t.AdvanceTo(At(1 + i, 9));
                    Keep(shelf, place, t, new DateTime(2026, 12, 10 + i, 0, 0, 0, DateTimeKind.Utc));
                }
                Assert.IsTrue(shelf.Full);
                Assert.AreEqual(places[2], shelf.Latest.place);
                Assert.AreEqual(places[0], shelf.PlaceFor(ScenarioDef.Sandbox), "the one left alone for longest");
                // going back to the first one makes it the latest again
                var again = new Timeline(20, ScenarioDef.Sandbox); again.AdvanceTo(At(6, 9));
                Keep(shelf, places[0], again, new DateTime(2026, 12, 20, 0, 0, 0, DateTimeKind.Utc));
                Assert.AreEqual(places[0], shelf.Latest.place);
                Assert.AreEqual(places[1], shelf.PlaceFor(ScenarioDef.Sandbox));
                // a place that can no longer be read is free, and is never offered
                foreach (var file in Directory.GetFiles(Path.Combine(dir, places[1]), "goa_save*")) File.WriteAllText(file, "{");
                shelf.Changed();
                UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
                Assert.IsFalse(shelf.Full);
                Assert.AreEqual(places[1], shelf.PlaceFor(ScenarioDef.Sandbox));
            }
            finally { UnityEngine.TestTools.LogAssert.ignoreFailingMessages = false; Directory.Delete(dir, true); }
        }

        // ------------------------------------------------------------------ what belongs to one world

        /// <summary>
        /// The points and the longest run in the morning paper are those of that village. A visit to another world used to begin
        /// the day again with nothing, and what was made there was in the village's paper.
        /// </summary>
        [Test]
        public void TheDayBelongsToTheWorldItWasMadeIn()
        {
            var dir = TempDir();
            Profile.Pretend(new ProfileData());
            try
            {
                var shelf = new WorldShelf(dir);
                var score = new ScoreKeeper();
                Timeline Begin(ulong seed, ScenarioDef sc)
                {
                    var t = new Timeline(seed, sc);
                    t.AdvanceTo(At(1, 9));
                    t.Day.Begin(Gazette.DayOf(t.World.Time));
                    return t;
                }
                void Falls(Timeline t, int n)
                {
                    score.Day = t.Day;      // (what GameSession does whenever a world comes on)
                    t.Act(PlayerInput.Grant(9));
                    t.Act(PlayerInput.Nudge(Find(t.World, PropType.ShopSign).id, default));
                    int act = t.World.Ledger.Events.Last(e => e.IsIntervention).id;
                    for (int i = 0; i < n; i++) score.Event(t.World, t.World.Record(SimEventType.Tumble, "test", "", 1, new[] { act }, new[] { 1 }, new Vec2(0, 0), false, Look.Fall), true);
                    score.End();
                }
                Timeline Back(string place)
                {
                    var f = shelf.At(place).Read();
                    return Timeline.FromSave(f.timelines[0], shelf.At(place).ReadWorld(f.timelines[0].worldFile));
                }

                var home = Begin(9, ScenarioDef.Sandbox);
                Falls(home, 2);
                Assert.AreEqual((40, 2), (home.Day.points, home.Day.combo));
                Keep(shelf, "", home, new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));

                // a bonus world and a second village, each with a day of its own
                int day = 2;
                foreach (var sc in new[] { ScenarioDef.BonusFestival, ScenarioDef.Sandbox })
                {
                    var other = Begin(12, sc);
                    Assert.AreEqual((0, 0), (other.Day.points, other.Day.combo), sc.id + " begins with nothing");
                    Falls(other, 5);
                    Assert.AreEqual(5, other.Day.combo);
                    string place = shelf.PlaceFor(sc);
                    Keep(shelf, place, other, new DateTime(2026, 12, day++, 0, 0, 0, DateTimeKind.Utc));
                    Assert.AreEqual((other.Day.day, other.Day.points, 5), (Back(place).Day.day, Back(place).Day.points, Back(place).Day.combo), sc.id);
                }

                // and home again: the day goes on where it was
                var back = Back("");
                Assert.AreEqual((home.Day.day, 40, 2), (back.Day.day, back.Day.points, back.Day.combo));
                Falls(back, 1);
                Assert.AreEqual((60, 2), (back.Day.points, back.Day.combo));
                Assert.AreEqual((0, 0), (Profile.Data.dayPoints, Profile.Data.dayCombo), "the player carries nothing of it about");

                // another history of the same village is another world, too
                Assert.AreEqual(DaySheet.Unknown, back.Branch(At(1, 8), "II").Day.day);
                Assert.AreEqual(60, back.Day.points);
            }
            finally { Profile.Pretend(null); Directory.Delete(dir, true); }
        }

        /// <summary>Older versions kept the day with the player: the village that was lived in last takes it along, once.</summary>
        [Test]
        public void AnOlderSaveFindsItsDayInTheProfile()
        {
            var t = new Timeline(9, ScenarioDef.Sandbox);
            t.AdvanceTo(At(1, 9));
            t.Day.Begin(2); t.Day.points = 500; t.Day.combo = 4;
            var f = SaveOf(t);
            f.glimpse = true; f.branches = 3;
            string json = UnityEngine.JsonUtility.ToJson(f);
            var now = UnityEngine.JsonUtility.FromJson<SaveFile>(json);
            Assert.AreEqual((2L, 500, 4), (now.timelines[0].day, now.timelines[0].dayPoints, now.timelines[0].dayCombo));
            Assert.AreEqual((true, 3), (now.glimpse, now.branches));

            string before = System.Text.RegularExpressions.Regex.Replace(json, ",\"(day|dayPoints|dayCombo|glimpse|branches)\":[^,}\\]]+", "");
            StringAssert.DoesNotContain("\"day", before); StringAssert.DoesNotContain("glimpse", before); StringAssert.DoesNotContain("branches", before);
            var old = UnityEngine.JsonUtility.FromJson<SaveFile>(before);
            Assert.AreEqual((false, 0), (old.glimpse, old.branches));
            var back = Timeline.FromSave(old.timelines[0]);
            Assert.AreEqual(DaySheet.Unknown, back.Day.day);
            Assert.AreEqual(t.World.Time, back.World.Time);
            try
            {
                Profile.Pretend(new ProfileData { points = 9000, dayPoints = 1234, dayCombo = 7 });
                Profile.TakeDay(back.Day);
                Assert.AreEqual((1234, 7), (back.Day.points, back.Day.combo));
                Assert.AreEqual((9000L, 0, 0), (Profile.Data.points, Profile.Data.dayPoints, Profile.Data.dayCombo));
                Profile.TakeDay(t.Day);
                Assert.AreEqual((0, 0), (t.Day.points, t.Day.combo), "there is nothing left for a second one");
            }
            finally { Profile.Pretend(null); }
        }

        /// <summary>A world that begins again still has what an ad has earned there; another one in the same place does not.</summary>
        [Test]
        public void ASaveKnowsItsOwnWorld()
        {
            foreach (var sc in ScenarioDef.All)
            {
                var f = SaveOf(new Timeline(9, sc));
                Assert.IsTrue(f.Is(sc, 9), sc.id);
                Assert.IsFalse(f.Is(sc, 10), sc.id + ": another seed is another village");
                foreach (var other in ScenarioDef.All.Where(s => s != sc)) Assert.IsFalse(f.Is(other, 9), sc.id + " is not " + other.id);
            }
            Assert.IsFalse(new SaveFile().Is(ScenarioDef.Sandbox, 9));
        }

        // ------------------------------------------------------------------ comparing everything

        /// <summary>Every field of every object, except those marked [Cache] and event handlers.</summary>
        static void Same(object a, object b, string path)
        {
            if (a == null || b == null) { Assert.IsTrue(a == null && b == null, path + ": one of them is missing"); return; }
            var type = a.GetType();
            Assert.AreEqual(type, b.GetType(), path);
            if (type.IsPrimitive || type.IsEnum || a is string) { if (!a.Equals(b)) Assert.Fail($"{path}: {a} became {b}"); return; }
            if (a is Delegate) return;
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(HashSet<>))
            {
                CollectionAssert.AreEqual(((IEnumerable)a).Cast<object>().Select(x => x.ToString()).OrderBy(x => x, StringComparer.Ordinal).ToList(),
                    ((IEnumerable)b).Cast<object>().Select(x => x.ToString()).OrderBy(x => x, StringComparer.Ordinal).ToList(), path);
                return;
            }
            if (a is IEnumerable ea)
            {
                // lists and maps, in order: the rules walk some maps in order
                var ia = ea.GetEnumerator(); var ib = ((IEnumerable)b).GetEnumerator();
                for (int i = 0; ; i++)
                {
                    bool ma = ia.MoveNext(), mb = ib.MoveNext();
                    Assert.AreEqual(ma, mb, path + ": different length");
                    if (!ma) return;
                    Same(ia.Current, ib.Current, $"{path}[{i}]");
                }
            }
            for (var t = type; t != null && t != typeof(object); t = t.BaseType)
                foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (f.IsDefined(typeof(CacheAttribute), false) || typeof(Delegate).IsAssignableFrom(f.FieldType) || f.FieldType == typeof(ScenarioDef)) continue;
                    Same(f.GetValue(a), f.GetValue(b), path + "." + f.Name);
                }
        }
    }
}
