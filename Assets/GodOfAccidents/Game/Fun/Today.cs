using System;
using GOA.Sim;

namespace GOA.Game
{
    /// <summary>
    /// A reason to look in every day: a small gift, and three tasks that open a chest when all are done. Missing a day
    /// costs nothing: the gifts simply carry on from where they were.
    /// </summary>
    public static class Today
    {
        public enum Count { Topple, Laugh, Quarrel, Introduce, Toys, Miracle, Wish, Points, Combo, Strike, Fly, Stars }

        public struct Task
        {
            public Count count; public int need; public string text;
            public Task(Count c, int n, string t) { count = c; need = n; text = t; }
        }

        static readonly Task[] Light =
        {
            new Task(Count.Topple, 8, "Knock 8 villagers off their feet"),
            new Task(Count.Toys, 3, "Make trouble with 3 different things"),
            new Task(Count.Laugh, 3, "Make people laugh 3 times"),
            new Task(Count.Introduce, 2, "Get 2 pairs of people talking"),
        };
        static readonly Task[] Middling =
        {
            new Task(Count.Combo, 9, "Keep a run going for 9 mishaps"),
            new Task(Count.Quarrel, 2, "Start 2 quarrels"),
            new Task(Count.Miracle, 2, "Work 2 miracles"),
            new Task(Count.Fly, 5, "Send 5 villagers flying"),
        };
        static readonly Task[] Stiff =
        {
            new Task(Count.Strike, 2, "Bowl over three at once, twice"),
            new Task(Count.Points, 2500, "Score 2,500 mischief"),
            new Task(Count.Wish, 3, "Grant 3 wishes"),
            new Task(Count.Topple, 25, "Knock 25 villagers off their feet"),
            new Task(Count.Stars, 3, "Earn 3 stars in a morning paper"),
        };

        public static int ChestPoints => Profile.Prize(500);

        public static event Action<Task> OnTaskDone;
        public static event Action OnAllDone;

        static string Now => DateTime.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>Starts a new day if there is one. True when it did.</summary>
        public static bool Roll()
        {
            var d = Profile.Data;
            string now = Now;
            if (d.day == now) return false;
            d.day = now;
            d.daysPlayed++;
            d.giftTaken = false; d.chestTaken = false;
            d.progress = new int[3];
            d.toysToday = "";
            Profile.Touch();
            return true;
        }

        /// <summary>The day's three tasks: the same for everybody, one easy, one middling and one stiff.</summary>
        public static Task[] Tasks
        {
            get
            {
                uint h = 2166136261;
                foreach (char c in Profile.Data.day) h = (h ^ c) * 16777619;
                var light = Light[h % (uint)Light.Length];
                uint k = (h >> 11) % (uint)Stiff.Length;
                if (Stiff[k].count == light.count) k = (k + 1) % (uint)Stiff.Length;   // never the same thing twice, once easy and once stiff
                return new[] { light, Middling[(h >> 5) % (uint)Middling.Length], Stiff[k] };
            }
        }

        public static bool AllDone
        {
            get
            {
                var t = Tasks; var p = Profile.Data.progress;
                for (int i = 0; i < 3; i++) if (p[i] < t[i].need) return false;
                return true;
            }
        }

        public static bool ChestReady => AllDone && !Profile.Data.chestTaken;

        /// <summary>Today's gift grows through a round of seven days, then starts again.</summary>
        public static int GiftDay => (Math.Max(1, Profile.Data.daysPlayed) - 1) % 7 + 1;
        public static int GiftPoints => GiftOf(GiftDay);
        /// <summary>A little more every day, and a big one at the end of the round.</summary>
        public static int GiftOf(int day) => Profile.Prize(day == 7 ? 1000 : 100 + 50 * (day - 1));

        public static void Add(Count what, int n = 1) => Move(what, v => v + n);

        /// <summary>For tasks about a best: only a better one counts.</summary>
        public static void Reach(Count what, int best) => Move(what, v => Math.Max(v, best));

        static void Move(Count what, Func<int, int> next)
        {
            Roll();
            var tasks = Tasks; var p = Profile.Data.progress;
            for (int i = 0; i < 3; i++)
            {
                if (tasks[i].count != what || p[i] >= tasks[i].need) continue;
                p[i] = Math.Min(tasks[i].need, next(p[i]));
                Profile.Touch();
                if (p[i] < tasks[i].need) continue;
                OnTaskDone?.Invoke(tasks[i]);
                if (AllDone) OnAllDone?.Invoke();
            }
        }

        /// <summary>Everything that goes back to the player counts towards the day's tasks.</summary>
        public static void Event(World w, SimEvent e)
        {
            if (e.roots.Length == 0) return;
            if (ScoreKeeper.IsFall(e)) { Add(Count.Topple); if (e.look == Look.Fly || e.look == Look.Butt || e.look == Look.Bowled) Add(Count.Fly); }
            switch (e.type)
            {
                case SimEventType.Laughter: Add(Count.Laugh); break;
                case SimEventType.Quarrel: case SimEventType.Brawl: Add(Count.Quarrel); break;
                case SimEventType.Meeting: case SimEventType.Friendship: case SimEventType.Courtship: Add(Count.Introduce); break;
                case SimEventType.Strike: Add(Count.Strike); break;
                case SimEventType.Prank:
                {
                    var toy = ToyAt(w, e);
                    var d = Profile.Data;
                    if (toy == null || d.toysToday.Contains("," + (int)toy.type + ",")) break;
                    d.toysToday += "," + (int)toy.type + ",";
                    Add(Count.Toys);
                    break;
                }
            }
        }

        /// <summary>The toy a prank came from (it is recorded where the toy stands).</summary>
        public static Prop ToyAt(World w, SimEvent e)
        {
            if (!e.hasPos) return null;
            foreach (var p in w.Props) if (World.IsToy(p.type) && Vec2.Distance(p.pos, e.pos) < 0.1f) return p;
            return null;
        }
    }
}
