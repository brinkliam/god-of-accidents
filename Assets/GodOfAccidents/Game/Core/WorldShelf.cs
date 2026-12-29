using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using GOA.Sim;
using UnityEngine;

namespace GOA.Game
{
    /// <summary>
    /// Where every saved world is kept. There is room for three villages of one's own, and each challenge and bonus world
    /// has a place to itself, so that trying one never costs anybody the village they have been living with. A round of Rush
    /// has one too, but nothing is ever put there.
    /// </summary>
    public sealed class WorldShelf
    {
        /// <summary>The first is where the game always used to save, so older saves are found there.</summary>
        static readonly string[] Places = { "", "village2", "village3" };
        static readonly string[] Names = { "First village", "Second village", "Third village" };
        public static int Room => Places.Length;

        /// <summary>What there is to say about a saved world without waking it up.</summary>
        public sealed class Kept
        {
            public string place;
            public string name;
            public bool village;           // one of the player's own places, not that of a challenge or a bonus world
            public ScenarioDef scenario;
            public long time;
            public int people;             // 0 = saved before this was written down
            public bool over;              // a challenge that has been lost
            public DateTime seen;
        }

        readonly string _root;
        readonly Dictionary<string, SaveStore> _stores = new Dictionary<string, SaveStore>();
        List<Kept> _kept;

        public WorldShelf(string root) { _root = root; }

        public SaveStore At(string place)
        {
            if (!_stores.TryGetValue(place, out var s))
                _stores[place] = s = new SaveStore(place.Length == 0 ? _root : Path.Combine(_root, place));
            return s;
        }

        static bool Visit(ScenarioDef s) => s.isChallenge || s.isBonus || s.isRush;
        /// <summary>A world to go on with another day. A round of Rush is over within two minutes or not at all.</summary>
        public static bool Keeps(ScenarioDef s) => !s.isRush;
        static string VisitPlace(ScenarioDef s) => "visit_" + s.id;

        /// <summary>Every world that can be gone on with, the one lived in last first.</summary>
        public IReadOnlyList<Kept> All
        {
            get
            {
                if (_kept != null) return _kept;
                _kept = new List<Kept>();
                foreach (var p in Places) Look(p, true);
                foreach (var s in ScenarioDef.All) if (Visit(s) && Keeps(s)) Look(VisitPlace(s), false);
                _kept.Sort((a, b) => b.seen.CompareTo(a.seen));
                return _kept;
            }
        }

        /// <summary>Something was written: look again the next time somebody asks.</summary>
        public void Changed() => _kept = null;

        /// <summary>The village that was lived in last (null when there is none).</summary>
        public Kept Latest { get { foreach (var k in All) if (k.village) return k; return null; } }

        public Kept Of(ScenarioDef s) { foreach (var k in All) if (!k.village && k.scenario.id == s.id) return k; return null; }

        /// <summary>No place is empty: a new village has to take the place of one of the others, and the player says which.</summary>
        public bool Full { get { int n = 0; foreach (var k in All) if (k.village) n++; return n >= Places.Length; } }

        /// <summary>Where a new world goes: an empty place if there is one, or else that of the village left alone for longest.</summary>
        public string PlaceFor(ScenarioDef s)
        {
            if (Visit(s)) return VisitPlace(s);
            string longest = Places[0];
            foreach (var k in All) if (k.village) longest = k.place;
            foreach (var p in Places) if (!Taken(p)) return p;
            return longest;
        }

        bool Taken(string place) { foreach (var k in All) if (k.place == place) return true; return false; }

        void Look(string place, bool village)
        {
            var f = At(place).Read();
            if (f == null) return;
            var t = f.timelines[Mathf.Clamp(f.active, 0, f.timelines.Count - 1)];
            DateTime.TryParse(f.savedAtUtc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var seen);
            var sc = ScenarioDef.Get(t.scenario);
            string name = village && !Visit(sc) ? Names[Array.IndexOf(Places, place)] : sc.title;   // (an older save can hold a challenge)
            _kept.Add(new Kept { place = place, name = name, village = village, scenario = sc, time = t.time, people = f.people, over = f.over, seen = seen });
        }
    }
}
