using System;
using System.Globalization;
using GOA.Sim;

namespace GOA.Game
{
    /// <summary>
    /// The day's Rush: one village and one miracle for everybody, every toy ready, a clock that runs out. Here is which
    /// village it is, what a round is worth in stars, and what it leaves behind in the player's profile. How a round goes is
    /// up to <see cref="RushRound"/>.
    /// </summary>
    public static class Rush
    {
        /// <summary>
        /// Whether it can be started from the title and from the morning paper. Not yet: in a round things are still pushed by
        /// tapping gold numbers, while everywhere else they are taken hold of. It opens when it is played by hand, too.
        /// </summary>
        public static readonly bool Open = false;

        public readonly struct Village
        {
            public readonly ulong seed;             // it also decides the day of the year (see World.Generate)
            public readonly int minute;             // of that day, when the round begins
            public readonly PowerType miracle;      // the same for everybody, whatever their rank has opened
            public readonly int par;                // what three stars take
            public Village(ulong seed, int minute, PowerType miracle, int par) { this.seed = seed; this.minute = minute; this.miracle = miracle; this.par = par; }
        }

        /// <summary>
        /// The villages that take turns, one a day, so that two days in a row differ in season and miracle. Found with SimBench
        /// (-goaRush 168) and checked by a test: change anything about how people live and they have to be looked for again.
        /// </summary>
        public static readonly Village[] Picked =
        {
            new Village(1, 741, PowerType.FrogRain, 58500),
            new Village(150, 786, PowerType.Stampede, 54500),
            new Village(159, 720, PowerType.CoinShower, 53500),
            new Village(52, 840, PowerType.Tremor, 67500),
            new Village(56, 900, PowerType.DanceFever, 54500),
            new Village(35, 741, PowerType.ShootingStar, 46500),
            new Village(157, 786, PowerType.FrogRain, 67500),
            new Village(54, 720, PowerType.Stampede, 65000),
            new Village(3, 900, PowerType.CoinShower, 80000),
            new Village(94, 720, PowerType.Tremor, 51500),
            new Village(98, 900, PowerType.DanceFever, 58500),
            new Village(77, 840, PowerType.ShootingStar, 64000),
            new Village(121, 741, PowerType.FrogRain, 59500),
            new Village(42, 720, PowerType.Stampede, 67000),
            new Village(21, 900, PowerType.CoinShower, 81000),
            new Village(112, 840, PowerType.Tremor, 74500),
            new Village(38, 900, PowerType.DanceFever, 64000),
            new Village(17, 840, PowerType.ShootingStar, 78000),
            new Village(109, 741, PowerType.FrogRain, 73000),
            new Village(30, 720, PowerType.Stampede, 55000),
            new Village(147, 786, PowerType.CoinShower, 76500),
            new Village(70, 840, PowerType.Tremor, 67000),
            new Village(110, 960, PowerType.DanceFever, 62000),
            new Village(113, 900, PowerType.ShootingStar, 63500),
            new Village(103, 960, PowerType.FrogRain, 85000),
            new Village(108, 900, PowerType.Stampede, 60000),
            new Village(87, 840, PowerType.CoinShower, 95000),
            new Village(124, 786, PowerType.Tremor, 69000),
            new Village(158, 840, PowerType.DanceFever, 59500),
            new Village(161, 900, PowerType.ShootingStar, 66000),
            new Village(31, 786, PowerType.FrogRain, 74500),
            new Village(120, 720, PowerType.Stampede, 60000),
            new Village(15, 960, PowerType.CoinShower, 82000),
            new Village(22, 741, PowerType.Tremor, 51000),
            new Village(86, 840, PowerType.DanceFever, 64500),
            new Village(119, 786, PowerType.ShootingStar, 57500),
        };

        static readonly DateTime First = new DateTime(2026, 1, 1);

        /// <summary>The village of a date. None comes back before all the others have had their day.</summary>
        public static Village Of(DateTime day)
        {
            int n = (int)(day.Date - First).TotalDays % Picked.Length;
            return Picked[n < 0 ? n + Picked.Length : n];
        }

        /// <summary>A date the way the profile keeps it, whatever calendar the device is set to.</summary>
        public static string Name(DateTime day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        /// <summary>A new round in the village of a date.</summary>
        public static RushRound Round(DateTime day, ProfileData d) => new RushRound(Of(day), Name(day), BestOf(d, Name(day)), d.rushBest);

        /// <summary>
        /// How far along to the third star the second one is. The third one takes nine tenths of what a good player makes on
        /// average (<see cref="Pretender"/>: three seconds between two pranks, mostly the best there is): most of their rounds
        /// reach it, one in seven of somebody's who plays along, none of somebody's who has to look for everything first.
        /// </summary>
        public const float SecondStar = 0.45f;

        /// <summary>What so many stars take. Any trouble at all is worth the first.</summary>
        public static int Need(int stars, int par) => stars >= 3 ? par : stars == 2 ? (int)Math.Round(par * SecondStar / 100) * 100 : 1;

        public static int Stars(int points, int par)
        {
            int n = 0;
            while (n < 3 && points >= Need(n + 1, par)) n++;
            return n;
        }

        /// <summary>
        /// The end of a round can leave nearly everybody on the ground, and nobody near a toy. Before it goes on, the village
        /// lives a little longer, until there is something to push again: two toys with two or more people near them. Mostly
        /// that is so at once, otherwise it takes a few minutes, and it never waits for more than half an hour.
        /// </summary>
        public static void Gather(World w)
        {
            for (long until = w.Time + 30 * SimTime.Minute; w.Time < until;)
            {
                int toys = 0;
                foreach (var p in w.Props) if (World.IsToy(p.type) && !World.Gathers(p.type) && p.state == 0 && w.InReach(p) > 1) toys++;
                if (toys >= 2) return;
                w.AdvanceTo(w.Time + 2 * SimTime.Minute);
            }
        }

        // ------------------------------------------------------------------ what is left of a round

        /// <summary>
        /// A round is a storm: everything at once, everything multiplied. This much of it counts towards the rank, and in one
        /// day no more than DailyRank, two or three good rounds. A good day in the village brings several times that: it stays
        /// the main game, however often somebody plays just once more.
        /// </summary>
        public const float RankShare = 0.05f;
        public const int DailyRank = 6000;

        public struct Booked
        {
            public int gained;              // towards the rank
            public bool full;               // the day has given all it can
            public bool bestToday, bestEver;
        }

        /// <summary>The best round of a date, 0 when there has been none.</summary>
        public static int BestOf(ProfileData d, string day) => d.rushDay == day ? d.rushToday : 0;

        /// <summary>
        /// Writes a round into the profile. A round that goes on afterwards (thirty seconds more) is written down again, and
        /// only what has been added counts. The points for the rank are for the caller to give: with them can come a new rank.
        /// </summary>
        public static Booked Book(ProfileData d, RushRound r)
        {
            if (d.rushDay != r.Day) { d.rushDay = r.Day; d.rushToday = d.rushRank = 0; }
            if (!r.Booked) d.rushRounds++;
            int worth = (int)(r.Points * RankShare);
            var b = new Booked
            {
                gained = Math.Max(0, Math.Min(worth - r.Given, DailyRank - d.rushRank)),
                bestToday = r.Points > r.TodayBefore,
                bestEver = r.EverBefore > 0 && r.Points > r.EverBefore,
            };
            r.Booked = true;
            r.Given = worth;
            r.Gained += b.gained;
            d.rushRank += b.gained;
            b.full = d.rushRank >= DailyRank;
            d.rushToday = Math.Max(d.rushToday, r.Points);
            d.rushBest = Math.Max(d.rushBest, r.Points);
            return b;
        }
    }

    /// <summary>
    /// One round: the clock and the score sheet. It counts the village's own time, not the player's, so a pause, an
    /// advertisement, a slow phone or a moment in slow motion never cost anybody a second.
    /// </summary>
    public sealed class RushRound
    {
        /// <summary>Seconds on the clock, and what an advertisement adds.</summary>
        public const float Length = 75, More = 30;
        /// <summary>When the time is up, the run under way may still go on for this long at most.</summary>
        public const float LastRun = 4.5f;
        /// <summary>What has been set off this shortly before may still arrive, too: pushing the barrels at the last second counts.</summary>
        public const float Fuse = 4;
        /// <summary>Village seconds that go by in one second on the clock (the speed at which people live).</summary>
        public const float Pace = 120;
        /// <summary>A run buys a second when it gets this long, and another one when it gets this long.</summary>
        public const int FirstSecond = 5, NextSecond = 12;

        public readonly Rush.Village Village;
        public readonly string Day;
        public readonly int TodayBefore, EverBefore;    // the bests there were when it began
        /// <summary>Everything is written down here instead of in the player's profile.</summary>
        public readonly ProfileData Sheet = new ProfileData();
        /// <summary>Entries of the Codex that were found on the way.</summary>
        public readonly System.Collections.Generic.List<string> Finds = new System.Collections.Generic.List<string>();

        /// <summary>The village stands still until the next act: only then does the clock begin to run.</summary>
        public bool Waiting { get; private set; } = true;
        /// <summary>Nothing more can be set off.</summary>
        public bool TimeUp { get; private set; }
        /// <summary>The last run has ended too.</summary>
        public bool Over { get; private set; }
        public bool MoreTaken { get; private set; }
        /// <summary>Seconds that runs have bought so far.</summary>
        public int Bought { get; private set; }
        /// <summary>What it has brought towards the player's rank.</summary>
        public int Gained { get; internal set; }
        internal bool Booked;
        internal int Given;         // what it would have brought by now if there were no limit to a day

        double _left = Length, _ends, _lastAct;

        public int Points => (int)Math.Min(int.MaxValue, Sheet.points);
        public int Stars => Rush.Stars(Points, Village.par);

        public RushRound(Rush.Village village, string day, int todayBefore = 0, int everBefore = 0)
        {
            Village = village; Day = day; TodayBefore = todayBefore; EverBefore = everBefore;
        }

        /// <summary>Seconds left on the clock at a moment of village time.</summary>
        public float Left(double now) => TimeUp ? 0 : (float)(Waiting ? _left : Math.Max(0, (_ends - now) / Pace));

        /// <summary>The player has done something. The first time, and the first time after the clock was wound up again, it starts.</summary>
        public void Acted(double now)
        {
            if (TimeUp) return;
            _lastAct = now;
            if (!Waiting) return;
            Waiting = false;
            _ends = now + _left * Pace;
        }

        /// <summary>The run has become this long. Returns the seconds that buys: there are none to be had once the time is up.</summary>
        public int Reached(int combo)
        {
            if (Waiting || TimeUp || combo != FirstSecond && combo != NextSecond) return 0;
            _ends += Pace;
            Bought++;
            return 1;
        }

        /// <summary>The village has moved on to this moment. <paramref name="combo"/>: how long the run is that is still going.</summary>
        public void Tick(double now, int combo)
        {
            if (Waiting || Over) return;
            if (now >= _ends) TimeUp = true;
            if (!TimeUp) return;
            bool coming = now < _lastAct + Fuse * Pace;
            if (now >= _ends + LastRun * Pace || combo == 0 && !coming) Over = true;
        }

        public bool CanHaveMore => Over && !MoreTaken;

        /// <summary>Once a round it can go on where it stopped: the village stands still until the next act.</summary>
        public bool Extend()
        {
            if (!CanHaveMore) return false;
            MoreTaken = true;
            TimeUp = Over = false;
            Waiting = true;
            _left = More;
            return true;
        }
    }
}
