using System;
using System.Collections.Generic;

namespace GOA.Sim
{
    [Serializable]
    public class Bookmark
    {
        public long time;
        public int eventId;
        public string title;
    }

    /// <summary>What the player has made of the day that is going on in a world, from one morning paper to the next.</summary>
    public sealed class DaySheet
    {
        public const long Unknown = -1;
        public long day = Unknown;     // the paper that will tell of it
        public int points, combo;      // the mischief, and the longest run

        public void Begin(long paper) { day = paper; points = combo = 0; }
        public void Copy(DaySheet o) { day = o.day; points = o.points; combo = o.combo; }
    }

    [Serializable]
    public class TimelineSave
    {
        public int version = 1;
        public string seed;            // ulong as string (JsonUtility-safe)
        public string scenario;
        public int rules = 1;          // the edition its first morning was lived by (saves from before editions have none)
        public long time;
        public string name;
        public string stateHash;
        public List<PlayerInput> inputs = new List<PlayerInput>();
        public List<Bookmark> bookmarks = new List<Bookmark>();
        // the world itself, so that loading never has to live every year again (older saves have none of these)
        public string worldFile = "";      // holds World.ToSnapshot()
        public long worldTime;
        public int worldInputs;            // how many of the inputs had happened by then
        // the day that is going on there (see DaySheet; older saves don't know)
        public long day = DaySheet.Unknown;
        public int dayPoints, dayCombo;
    }

    [Serializable]
    public class SaveFile
    {
        public int version = 1;
        public int generation;             // world files are written under a new name each time
        public int active;
        public List<TimelineSave> timelines = new List<TimelineSave>();
        public string savedAtUtc;
        // to tell saved worlds apart in a list without waking them up (0 and false in older saves)
        public int people;
        public bool over;                  // a challenge that has been lost
        // what an ad has earned here and has not been used yet: it waits with this world, and no other one gets it
        public bool glimpse;
        public int branches;               // how many timelines may be opened next to the first one (0 in older saves)

        /// <summary>Is it the world that begins with this scenario and this seed?</summary>
        public bool Is(ScenarioDef s, ulong seed) => timelines.Count > 0 && timelines[0].scenario == s.id && timelines[0].seed == seed.ToString();
    }

    /// <summary>How far a long job has got: the share done, and the moment of history it has reached.</summary>
    public readonly struct Progress
    {
        public readonly float part;
        public readonly long time;
        public Progress(float part, long time) { this.part = part; this.time = time; }
    }

    /// <summary>A world as it was at one moment, and how many of its timeline's inputs had already happened.</summary>
    public sealed class Moment
    {
        public readonly long Time;
        public readonly int Inputs;
        public readonly byte[] Data;
        public Moment(World w, int inputs) { Time = w.Time; Inputs = inputs; Data = w.ToSnapshot(); }
    }

    /// <summary>A handful of kept moments spread over a history, so going back never starts from the first morning.</summary>
    public sealed class Moments
    {
        const int Max = 10;
        readonly List<Moment> _list = new List<Moment>();
        double _work, _between = 1.2;
        public int Count => _list.Count;

        /// <summary>Told how long the simulation has been working; now and then keeps the world as it is.</summary>
        public void Worked(World w, int inputs, double seconds)
        {
            _work += seconds;
            if (_work >= _between) Keep(w, inputs);
        }

        public Moment Keep(World w, int inputs)
        {
            _work = 0;
            if (_list.Count > 0)
            {
                var last = _list[_list.Count - 1];
                if (last.Time == w.Time && last.Inputs == inputs) return last;
            }
            var m = new Moment(w, inputs);
            _list.Add(m);
            if (_list.Count > Max)
            {
                // too many: keep every other one, and space the next ones out twice as far
                for (int i = _list.Count - 3; i > 0; i -= 2) _list.RemoveAt(i);
                _between *= 2;
            }
            return m;
        }

        /// <summary>The latest moment by which at most this many inputs had happened, no later than a time (null if none).</summary>
        public Moment Nearest(int inputs, long until)
        {
            for (int k = _list.Count - 1; k >= 0; k--) if (_list[k].Inputs <= inputs && _list[k].Time <= until) return _list[k];
            return null;
        }

        /// <summary>Start with another history's moments, up to the point where the two part ways.</summary>
        public void TakeFrom(Moments other, int inputs, long until)
        {
            foreach (var m in other._list) if (m.Inputs <= inputs && m.Time <= until) _list.Add(m);
            _between = other._between;
        }
    }

    /// <summary>
    /// Living a stretch of history again, one slice per Step, so the screen never freezes while it happens.
    /// Nothing in the game may call a long AdvanceTo from a button: use this (or a ...Steps method built on it).
    /// </summary>
    public sealed class Rebuild
    {
        const long Slice = 2 * SimTime.Hour;
        public readonly World World;
        /// <summary>Moments to keep on the way (null when this world is only looked at and thrown away).</summary>
        public Moments Moments;
        readonly IList<PlayerInput> _inputs;
        readonly long _from, _until;
        readonly System.Diagnostics.Stopwatch _clock = new System.Diagnostics.Stopwatch();
        int _next;
        public bool Done { get; private set; }

        public Rebuild(World start, IList<PlayerInput> inputs, int alreadyHappened, long until)
        {
            World = start; _inputs = inputs; _next = alreadyHappened; _from = start.Time; _until = until;
        }

        public Progress Progress => new Progress(Done || _until <= _from ? 1f : (float)((World.Time - _from) / (double)(_until - _from)), World.Time);

        public void Step()
        {
            if (Done) return;
            _clock.Restart();
            long to = Math.Min(_until, World.Time + Slice);
            while (_next < _inputs.Count && _inputs[_next].time <= to)
            {
                var i = _inputs[_next++];
                World.AdvanceTo(i.time);
                World.Apply(i);
            }
            World.AdvanceTo(to);
            Done = to >= _until;
            Moments?.Worked(World, _next, _clock.Elapsed.TotalSeconds);
        }

        public World Finish() { while (!Done) Step(); return World; }
    }

    /// <summary>
    /// One history. Its world is exactly (seed, scenario, inputs), which makes saving, replay, branching and
    /// counterfactual comparison exact rather than approximate. A few moments are kept along the way, so going back
    /// starts from the nearest one and not from the first morning.
    /// </summary>
    public sealed class Timeline
    {
        public readonly ulong Seed;
        public readonly ScenarioDef Scenario;
        /// <summary>The edition of the rules its first morning was lived by. (A recorded input may have upgraded it since.)</summary>
        public readonly int StartRules;
        public readonly List<PlayerInput> Inputs = new List<PlayerInput>();
        public readonly List<Bookmark> Bookmarks = new List<Bookmark>();
        public World World { get; private set; }
        public string Name = "Prime Timeline";
        /// <summary>The player has been told how the challenge ended here: it is not announced a second time.</summary>
        public bool ResultSeen;
        /// <summary>The day that is going on here. It belongs to this world alone: a visit to another one leaves it as it is.</summary>
        public readonly DaySheet Day = new DaySheet();

        public Timeline(ulong seed, ScenarioDef scenario, int rules = World.LatestRules)
        {
            Seed = seed;
            Scenario = scenario;
            StartRules = rules;
            World = new World(seed, scenario, rules);
        }

        Timeline(ulong seed, ScenarioDef scenario, int rules, World w, IEnumerable<PlayerInput> inputs)
        {
            Seed = seed; Scenario = scenario; StartRules = rules; World = w;
            foreach (var i in inputs) Inputs.Add(i.Clone());
        }

        public PowerResult Act(PlayerInput input)
        {
            var i = input.Clone();
            i.time = World.Time;
            var r = World.Apply(i);
            if (r.ok) Inputs.Add(i);
            return r;
        }

        /// <summary>Bring an older village up to the current edition of the rules: a recorded input like any other, so its past stays exact.</summary>
        public void Modernise()
        {
            if (World.Rules < World.LatestRules) Act(PlayerInput.Upgrade(World.LatestRules));
        }

        public void AdvanceTo(long t) => World.AdvanceTo(t);

        /// <summary>Moments kept along the way, to go back to.</summary>
        public Moments Moments { get; private set; } = new Moments();

        /// <summary>Told how long the simulation has been working on this world; now and then keeps a moment.</summary>
        public void Worked(double seconds) => Moments.Worked(World, Inputs.Count, seconds);

        /// <summary>Keep the world as it is now.</summary>
        public Moment KeepMoment() => Moments.Keep(World, Inputs.Count);

        Moment _now;
        /// <summary>The world as it is now, ready to be written to disk (made again only once it has moved on).</summary>
        public Moment Now()
        {
            if (_now == null || _now.Time != World.Time || _now.Inputs != Inputs.Count) _now = new Moment(World, Inputs.Count);
            return _now;
        }

        // ------------------------------------------------------------------ living it again

        /// <summary>
        /// This history again up to a time, with the given inputs (some of this timeline's own, in order), starting from
        /// the nearest kept moment that they agree with.
        /// </summary>
        public Rebuild Again(IList<PlayerInput> inputs, long until)
        {
            int same = 0;
            while (same < inputs.Count && same < Inputs.Count && ReferenceEquals(inputs[same], Inputs[same])) same++;
            var m = Moments.Nearest(same, until);
            return m != null ? new Rebuild(World.FromSnapshot(m.Data), inputs, m.Inputs, until)
                : new Rebuild(new World(Seed, Scenario, StartRules), inputs, 0, until);
        }

        /// <summary>This timeline's own inputs from before a time.</summary>
        public List<PlayerInput> InputsBefore(long at)
        {
            var kept = new List<PlayerInput>();
            foreach (var i in Inputs) if (i.time < at) kept.Add(i);
            return kept;
        }

        /// <summary>The whole history from the first morning, in one go (tests and tools: the game uses Again).</summary>
        public static World Replay(ulong seed, ScenarioDef scenario, IList<PlayerInput> inputs, long until, int rules = World.LatestRules)
            => new Rebuild(new World(seed, scenario, rules), inputs, 0, until).Finish();

        /// <summary>An identical copy of this world as it is now.</summary>
        public World CloneWorld() => World.FromSnapshot(World.ToSnapshot());

        /// <summary>A new timeline that shares this history up to (but not including inputs at) the given time.</summary>
        public IEnumerable<Progress> BranchSteps(long at, string name, Action<Timeline> done)
        {
            var kept = InputsBefore(at);
            var r = Again(kept, at);
            while (!r.Done) { r.Step(); yield return r.Progress; }
            var t = new Timeline(Seed, Scenario, StartRules, r.World, kept) { Name = name };
            foreach (var b in Bookmarks) if (b.time < at) t.Bookmarks.Add(b);
            t.Moments.TakeFrom(Moments, kept.Count, at);
            done(t);
        }

        public Timeline Branch(long at, string name)
        {
            Timeline t = null;
            foreach (var _ in BranchSteps(at, name, x => t = x)) { }
            return t;
        }

        /// <summary>When the most recent power was used (or the first morning, if none was).</summary>
        public long LastInterventionTime()
        {
            for (int k = Inputs.Count - 1; k >= 0; k--) if (Inputs[k].kind == InputKind.Power) return Inputs[k].time;
            return World.StartTime;
        }

        /// <summary>Undo the most recent power (used by the "Second Chance" reward).</summary>
        public Timeline RewindLastIntervention() => Branch(LastInterventionTime(), Name);

        public void AddBookmark(SimEvent e)
        {
            foreach (var b in Bookmarks) if (b.eventId == e.id) return;
            Bookmarks.Add(new Bookmark { time = e.time, eventId = e.id, title = e.title });
        }

        public TimelineSave ToSave()
        {
            var s = new TimelineSave
            {
                seed = Seed.ToString(), scenario = Scenario.id, rules = StartRules, time = World.Time, name = Name,
                stateHash = World.StateHash().ToString(), worldTime = World.Time, worldInputs = Inputs.Count,
                day = Day.day, dayPoints = Day.points, dayCombo = Day.combo
            };
            foreach (var i in Inputs) s.inputs.Add(i.Clone());
            s.bookmarks.AddRange(Bookmarks);
            return s;
        }

        /// <summary>
        /// Bring a saved timeline back. With its world file this takes a moment; without one (older saves, or a damaged
        /// file) the whole history is lived again from the first morning.
        /// </summary>
        public static IEnumerable<Progress> FromSaveSteps(TimelineSave s, byte[] world, Action<Timeline> done)
        {
            ulong seed = ulong.Parse(s.seed);
            var sc = ScenarioDef.Get(s.scenario);
            World w = null;
            if (world != null && s.worldInputs <= s.inputs.Count && s.worldTime <= s.time)
            {
                try { w = World.FromSnapshot(world); } catch (FormatException) { w = null; }
                if (w != null && (w.Seed != seed || w.Scenario.id != sc.id || w.Time != s.worldTime)) w = null;
            }
            int happened = w != null ? s.worldInputs : 0;
            int rules = Math.Max(1, s.rules);
            var r = new Rebuild(w ?? new World(seed, sc, rules), s.inputs, happened, s.time) { Moments = new Moments() };
            while (!r.Done) { r.Step(); yield return r.Progress; }
            var t = new Timeline(seed, sc, rules, r.World, s.inputs) { Name = s.name ?? "Restored Timeline" };
            if (s.bookmarks != null) t.Bookmarks.AddRange(s.bookmarks);
            t.Day.day = s.day; t.Day.points = s.dayPoints; t.Day.combo = s.dayCombo;
            t.Moments = r.Moments;
            t.KeepMoment();
            done(t);
        }

        public static Timeline FromSave(TimelineSave s, byte[] world = null)
        {
            Timeline t = null;
            foreach (var _ in FromSaveSteps(s, world, x => t = x)) { }
            return t;
        }

        public bool VerifyHash(TimelineSave s) => s.stateHash == World.StateHash().ToString();
    }

    public class TimelineComparison
    {
        public int popA, popB;
        public Era eraA, eraB;
        public int techsA, techsB;
        public string elderA = "", elderB = "";
        public float prosperityA, prosperityB;
        public readonly List<SimEvent> onlyInA = new List<SimEvent>();
        public readonly List<SimEvent> onlyInB = new List<SimEvent>();
        public int firstDivergenceEvent = -1;
    }

    public static class Counterfactual
    {
        static string Sig(SimEvent e) => ((int)e.type) + "|" + e.title + "|" + SimTime.DayIndex(e.time);

        /// <summary>Compare two worlds at the same moment. Because randomness is context-keyed, events that were not
        /// influenced by the difference between them line up exactly; whatever is left over genuinely diverged.</summary>
        public static TimelineComparison Compare(World a, World b, int minMagnitude = 2)
        {
            var r = new TimelineComparison
            {
                popA = a.Population, popB = b.Population, eraA = a.Era, eraB = b.Era, techsA = a.Techs.Count, techsB = b.Techs.Count,
                prosperityA = a.Prosperity, prosperityB = b.Prosperity,
                elderA = a.GetCitizen(a.ElderId)?.Name ?? "-", elderB = b.GetCitizen(b.ElderId)?.Name ?? "-",
            };
            var sa = new HashSet<string>(); var sb = new HashSet<string>();
            foreach (var e in a.Ledger.Events) if (e.type != SimEventType.Intervention) sa.Add(Sig(e));
            foreach (var e in b.Ledger.Events) if (e.type != SimEventType.Intervention) sb.Add(Sig(e));
            foreach (var e in a.Ledger.Events)
                if (e.type != SimEventType.Intervention && e.magnitude >= minMagnitude && !sb.Contains(Sig(e))) r.onlyInA.Add(e);
            foreach (var e in b.Ledger.Events)
                if (e.type != SimEventType.Intervention && e.magnitude >= minMagnitude && !sa.Contains(Sig(e))) r.onlyInB.Add(e);
            return r;
        }

        public class Glimpse
        {
            public long horizon;
            public readonly List<SimEvent> newEvents = new List<SimEvent>();
            public readonly List<SimEvent> preventedEvents = new List<SimEvent>();
            public bool valid;
            public string error = "";
        }

        static readonly PlayerInput[] NoInputs = new PlayerInput[0];

        /// <summary>Look ahead: what happens over the horizon if this input is made now, versus if it isn't?</summary>
        public static IEnumerable<Progress> ForeseeSteps(Timeline t, PlayerInput hypothetical, long horizon, Action<Glimpse> done)
        {
            var g = new Glimpse { horizon = horizon };
            var with = t.CloneWorld();
            var i = hypothetical.Clone();
            i.time = with.Time;
            var res = with.Apply(i);
            if (!res.ok) { g.error = res.message; done(g); yield break; }
            long until = with.Time + horizon;
            var a = new Rebuild(with, NoInputs, 0, until);
            var b = new Rebuild(t.CloneWorld(), NoInputs, 0, until);
            while (!a.Done) { a.Step(); yield return new Progress(a.Progress.part * 0.5f, a.World.Time); }
            while (!b.Done) { b.Step(); yield return new Progress(0.5f + b.Progress.part * 0.5f, b.World.Time); }
            var cmp = Compare(a.World, b.World, 1);
            g.newEvents.AddRange(cmp.onlyInA);
            g.preventedEvents.AddRange(cmp.onlyInB);
            g.valid = true;
            done(g);
        }

        public static Glimpse Foresee(Timeline t, PlayerInput hypothetical, long horizon)
        {
            Glimpse g = null;
            foreach (var _ in ForeseeSteps(t, hypothetical, horizon, x => g = x)) { }
            return g;
        }
    }
}
