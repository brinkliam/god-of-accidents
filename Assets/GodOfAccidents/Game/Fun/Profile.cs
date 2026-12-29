using System;
using GOA.Sim;
using UnityEngine;

namespace GOA.Game
{
    /// <summary>What the player keeps from one world to the next: mischief points, the miracle bar and today's tasks.</summary>
    [Serializable]
    public sealed class ProfileData
    {
        public int version = 1;
        public long points;                 // every point ever scored
        public int bestCombo, bestRun;      // the longest run of mishaps, and the most points in one
        public float charge;                // the miracle bar, 0..1
        public int toppled, laughs, wishes, miracles, strikes;
        public string day = "";             // the day (on the player's own clock) that the fields below belong to
        public int daysPlayed;
        public bool giftTaken, chestTaken;
        public int[] progress = new int[3];
        public string toysToday = "";
        public bool guided;                 // the guided first prank has been played (or skipped)
        public bool hands;                  // they know that everything loose can be taken hold of
        public int dayPoints, dayCombo;     // the village's day, where older versions kept it (see TakeDay: now it is kept with its world)
        public int bestDay, papers;
        public int farRoll, farThrow, skips;    // the furthest a pebble or a barrel has rolled, the furthest throw (metres), and the most skips on the water
        public string rushDay = "";         // the day (on the player's own clock) that the next two belong to
        public int rushToday, rushRank;     // the best round of Rush that day, and what its rounds have given towards the rank
        public int rushBest, rushRounds;    // the best round ever, and how many there have been
    }

    public static class Profile
    {
        const string Key = "goa_profile";
        static ProfileData _d;
        static bool _dirty, _pretend;
        static float _saveAt;

        public static ProfileData Data
        {
            get
            {
                if (_d != null) return _d;
                try { _d = JsonUtility.FromJson<ProfileData>(PlayerPrefs.GetString(Key, "")); }
                catch (Exception ex) { Debug.LogWarning("[GOA] profile could not be read: " + ex.Message); }
                _d ??= new ProfileData();
                if (_d.progress == null || _d.progress.Length != 3) _d.progress = new int[3];
                return _d;
            }
        }

        public static void Touch() => _dirty = true;

        /// <summary>
        /// Older versions wrote the village's day down here, and not with the village. The village that was lived in last takes it
        /// along when it comes back.
        /// </summary>
        public static void TakeDay(DaySheet into)
        {
            into.points = Data.dayPoints; into.combo = Data.dayCombo;
            Data.dayPoints = Data.dayCombo = 0;
            Touch();
        }

        /// <summary>For tests: play with this profile and never write it down. Null goes back to the real one.</summary>
        public static void Pretend(ProfileData d) { _d = d; _pretend = d != null; _dirty = false; }

        /// <summary>Written a few seconds after something changed, so a flood of points is one write and not fifty.</summary>
        public static void Tick()
        {
            if (!_dirty) { _saveAt = Time.unscaledTime + 5f; return; }
            if (Time.unscaledTime > _saveAt) Save();
        }

        public static void Save()
        {
            _saveAt = Time.unscaledTime + 5f;
            if (!_dirty || _d == null || _pretend) return;
            _dirty = false;
            PlayerPrefs.SetString(Key, JsonUtility.ToJson(_d));
            PlayerPrefs.Save();
        }

        // ------------------------------------------------------------------ ranks

        static readonly string[] Titles =
        {
            "Stray Breeze", "Loose Pebble", "Minor Nuisance", "Lane Imp", "Slippery Step", "Village Gremlin", "Goat Whisperer", "Loose Wheel",
            "Trickster", "Walking Omen", "Maker of Mayhem", "Dread Coincidence", "Hand of Fate", "Almost a God", "God of Accidents",
        };
        // the first two within minutes, the third and fourth in the first day, then about one for each good day in the
        // village, then one for several (a good day is 15,000 to 50,000, measured with SimBench -goaPlay)
        static readonly int[] Need = { 0, 300, 1500, 5000, 12000, 25000, 45000, 75000, 120000, 180000, 260000, 360000, 500000, 700000, 1000000 };
        /// <summary>At the top the same title is earned again and again: God of Accidents II, III, IV... There is always a next one.</summary>
        const int Again = 400000;

        /// <summary>How many titles there are. Ranks go on above the last of them.</summary>
        public static int Ranks => Titles.Length;
        public static int Rank => RankAt(Data.points);

        public static string Title(int rank)
        {
            int last = Titles.Length - 1;
            return rank <= last ? Titles[Mathf.Max(0, rank)] : Titles[last] + " " + Roman(rank - last + 1);
        }

        public static long PointsFor(int rank)
        {
            int last = Need.Length - 1;
            return rank <= last ? Need[Mathf.Max(0, rank)] : Need[last] + (long)Again * (rank - last);
        }

        public static int RankAt(long points)
        {
            int last = Need.Length - 1;
            if (points >= Need[last]) return last + (int)((points - Need[last]) / Again);
            int r = 0;
            while (points >= Need[r + 1]) r++;
            return r;
        }

        /// <summary>
        /// Gifts, chests, stars and wishes grow with the rank, or nobody would open them once a good day brings thousands.
        /// Always a round number.
        /// </summary>
        public static int Prize(int forBeginners)
        {
            float v = forBeginners * (1 + 0.6f * Rank);
            int step = v >= 1000 ? 50 : 10;
            return Mathf.RoundToInt(v / step) * step;
        }

        /// <summary>How far along to the next rank, 0..1.</summary>
        public static float RankProgress
        {
            get
            {
                int r = Rank;
                long from = PointsFor(r);
                return Mathf.Clamp01((Data.points - from) / (float)(PointsFor(r + 1) - from));
            }
        }

        static string Roman(int n)
        {
            string s = "";
            foreach (var (v, t) in new[] { (100, "C"), (90, "XC"), (50, "L"), (40, "XL"), (10, "X"), (9, "IX"), (5, "V"), (4, "IV"), (1, "I") })
                while (n >= v) { s += t; n -= v; }
            return s;
        }
    }

    /// <summary>The big ones: paid for with trouble instead of energy, and met one after another as the player's rank rises.</summary>
    public static class Miracles
    {
        public struct Info { public PowerType power; public string name, icon, hint, hold; public int rank; public float radius; public Color color; }

        public static readonly Info[] All =
        {
            new Info { power = PowerType.FrogRain, name = "Frog rain", icon = "frog", rank = 0, radius = 15, color = new Color(0.55f, 1.5f, 0.5f), hint = "Tap where it should rain frogs.", hold = "Hold your finger on the village, and lead the rain about." },
            new Info { power = PowerType.DanceFever, name = "Dance fever", icon = "dance", rank = 1, radius = 19, color = new Color(1.6f, 0.6f, 1.4f), hint = "Tap a crowd. Nobody will be able to stand still.", hold = "Hold your finger near people, and lead the dance through the village." },
            new Info { power = PowerType.CoinShower, name = "Coin shower", icon = "coins", rank = 3, radius = 12, color = new Color(1.6f, 1.35f, 0.6f), hint = "Tap where the silver should fall. Everyone nearby will come running.", hold = "Hold your finger down and draw: silver falls wherever it goes, and everybody runs after it." },
            new Info { power = PowerType.Tremor, name = "Tremor", icon = "tremor", rank = 5, radius = 20, color = new Color(1.6f, 0.75f, 0.4f), hint = "Tap where the ground should jump. Everything loose goes with it.", hold = "Hold your finger on the ground until it grumbles. Let go, and everything hops." },
            new Info { power = PowerType.ShootingStar, name = "Falling star", icon = "comet", rank = 7, radius = 24, color = new Color(0.7f, 1.1f, 1.9f), hint = "Tap where the star should fall. Somebody may never forget it.", hold = "Hold your finger where the star should come down. Let go, and it falls." },
            new Info { power = PowerType.Stampede, name = "Stampede", icon = "stampede", rank = 9, radius = 9, color = new Color(1.5f, 0.9f, 0.6f), hint = "Tap anywhere. Every goat, pig and sheep will come through the village.", hold = "Hold your finger down: every animal there is comes running after it. Take them through the village." },
        };

        public static Info Of(PowerType p)
        {
            foreach (var m in All) if (m.power == p) return m;
            return All[0];
        }

        public static bool Unlocked(PowerType p) => Profile.Rank >= Of(p).rank;

        /// <summary>The miracle that comes with a rank, if one does.</summary>
        public static Info? At(int rank)
        {
            foreach (var m in All) if (m.rank == rank) return m;
            return null;
        }

        /// <summary>The next one to look forward to.</summary>
        public static Info? Next
        {
            get
            {
                int r = Profile.Rank;
                foreach (var m in All) if (m.rank > r) return m;
                return null;
            }
        }
    }
}
