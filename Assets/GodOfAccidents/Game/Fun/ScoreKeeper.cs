using System;
using GOA.Sim;
using UnityEngine;

namespace GOA.Game
{
    /// <summary>
    /// Keeps score of the trouble the player causes. Everything that goes back to one of their acts is worth points;
    /// things that happen in quick succession make a run, and a run multiplies them. Points raise the player's rank and
    /// fill the miracle bar. It only ever listens: nothing here can change what happens in the village.
    /// </summary>
    public sealed class ScoreKeeper
    {
        /// <summary>Seconds in which the next thing has to go wrong to keep a run going.</summary>
        public const float Window = 6f;
        /// <summary>What fills the miracle bar once, in points before the multiplier (about two good pranks).</summary>
        const float ChargeNeeds = 420f;
        /// <summary>In a round against the clock, where everything happens at once: enough for three or four in a good one.</summary>
        public static float RoundNeeds = 900f;
        /// <summary>A miracle pays for only a small part of the next one: the bar is for trouble made by hand.</summary>
        const float MiracleShare = 0.2f;
        /// <summary>How long after an act its consequences still count towards a run. Later ones score, but quietly.</summary>
        const long Fresh = 6 * SimTime.Hour;

        public int Combo { get; private set; }
        public int RunPoints { get; private set; }
        /// <summary>What is left of the time to keep the run going, 1..0.</summary>
        public float Left { get; private set; }
        public int Multiplier => 1 + Mathf.Min(7, Combo / 3);
        /// <summary>How full the miracle bar is, 0..1.</summary>
        public float Bar => Sheet.charge;
        public bool Charged => Bar >= 1f;

        ProfileData _round;
        ProfileData Sheet => _round ?? Profile.Data;

        /// <summary>
        /// Where everything is written down from now on: on a sheet of its own for a round against the clock, so that
        /// nothing of it gets mixed up with the village's day, or (null) in the player's profile.
        /// </summary>
        public void Use(ProfileData round) { End(); _round = round; }

        /// <summary>
        /// The day in the world that is being played in. What is made there counts for the next morning paper of that world, and
        /// for no other.
        /// </summary>
        public DaySheet Day = new DaySheet();

        void Touch() { if (_round == null) Profile.Touch(); }

        /// <summary>Something scored: the event and the points it gave.</summary>
        public event Action<SimEvent, int> OnPoints;
        /// <summary>A run of mishaps is over: how many, and what they were worth together.</summary>
        public event Action<int, int> OnRun;
        public event Action<int> OnRank;
        public event Action OnCharged;

        public static bool IsFall(SimEvent e) => e.type == SimEventType.Tumble || e.type == SimEventType.Trip;

        /// <summary>What an event is worth before the multiplier. Zero for what goes by unnoticed.</summary>
        public static int Worth(SimEvent e)
        {
            switch (e.look)
            {
                case Look.Fly: case Look.Bonk: case Look.Butt: case Look.Bowled: case Look.Splat: return 30;
                case Look.Slip: return 25;
                case Look.Fall: return 20;
                case Look.Sheet: return 40;
                case Look.Bees: return 30;
                case Look.Frog: return 15;
                case Look.Dance: return Mathf.Clamp(e.actors.Length * 10, 20, 150);
                case Look.Wonder: return Mathf.Clamp(e.actors.Length * 6, 20, 100);
            }
            switch (e.type)
            {
                case SimEventType.Intervention: return 0;
                case SimEventType.Trip: case SimEventType.Tumble: case SimEventType.Panic: case SimEventType.ItemFound: return 20;
                case SimEventType.Strike: return e.title.Contains("sweep") ? 300 : 100;
                case SimEventType.Prank: case SimEventType.ItemDropped: case SimEventType.Miracle: return 10;
                case SimEventType.Laughter: case SimEventType.Meeting: return 25;
                case SimEventType.Quarrel: case SimEventType.Rivalry: return 35;
                case SimEventType.Brawl: case SimEventType.FireSpread: return 40;
                case SimEventType.Startled: case SimEventType.Injury: return 15;
                case SimEventType.CartRoll: return 50;
                case SimEventType.Friendship: case SimEventType.FireStarted: return 60;
                case SimEventType.Spark: case SimEventType.Heroism: case SimEventType.Rescue: case SimEventType.BuildingDestroyed: return 80;
                case SimEventType.WellBroken: case SimEventType.Courtship: case SimEventType.PolicyChange: return 100;
                case SimEventType.Apprenticeship: return 120;
                case SimEventType.Birth: case SimEventType.Election: return 150;
                case SimEventType.Marriage: return 200;
                case SimEventType.EraChange: return 300;
                case SimEventType.Invention: return 400;
                case SimEventType.Death: return 0;      // nobody scores off a funeral
                default: return e.magnitude * 8;
            }
        }

        /// <summary>Something happened that goes back to the player. <paramref name="watching"/> is false while the years fly by.</summary>
        public void Event(World w, SimEvent e, bool watching)
        {
            if (e.roots.Length == 0 || e.causes.Length == 0) return;
            int worth = Worth(e);
            if (worth <= 0) return;
            var d = Sheet;
            if (IsFall(e)) d.toppled++;
            else if (e.type == SimEventType.Laughter) d.laughs++;
            else if (e.type == SimEventType.Strike) d.strikes++;
            int points = worth;
            var act = w.Ledger.Get(e.roots[e.roots.Length - 1]);
            if (watching && w.Time - act.time < Fresh)
            {
                Combo++;
                Left = 1f;
                points = worth * Multiplier;
                RunPoints += points;
                if (Combo > d.bestCombo) d.bestCombo = Combo;
                if (Combo > Day.combo) Day.combo = Combo;
                if (RunPoints > d.bestRun) d.bestRun = RunPoints;
                Charge(worth / (_round == null ? ChargeNeeds : RoundNeeds) * (World.IsMiracle(act.power) ? MiracleShare : 1f));
            }
            Day.points += points;
            Give(points);
            OnPoints?.Invoke(e, points);
        }

        /// <summary>Points from outside a run (goals, wishes, gifts): they are never multiplied.</summary>
        public void Give(long points)
        {
            if (points <= 0) return;
            var d = Sheet;
            int before = Profile.RankAt(d.points);
            d.points += points;
            if (_round != null) return;   // nobody is promoted in the middle of a round
            Touch();
            int after = Profile.RankAt(d.points);
            if (after == before) return;
            Charge(1f);   // every new rank comes with a miracle to spend
            OnRank?.Invoke(after);
        }

        public void Charge(float by)
        {
            var d = Sheet;
            if (d.charge >= 1f) return;
            d.charge = Mathf.Min(1f, d.charge + by);
            Touch();
            if (d.charge >= 1f) OnCharged?.Invoke();
        }

        /// <summary>A miracle has been worked: the bar is empty again.</summary>
        public void Spend()
        {
            Sheet.charge = 0;
            Sheet.miracles++;
            Touch();
        }

        /// <summary>Time runs out on a run, but only while the village is moving.</summary>
        public void Tick(float dt)
        {
            if (Combo == 0) return;
            Left -= dt / Window;
            if (Left <= 0) End();
        }

        public void End()
        {
            int n = Combo, points = RunPoints;
            Combo = 0; RunPoints = 0; Left = 0;
            if (n > 0) OnRun?.Invoke(n, points);
        }
    }
}
