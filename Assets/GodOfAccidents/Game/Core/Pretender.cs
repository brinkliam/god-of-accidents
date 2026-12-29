using System.Collections.Generic;
using GOA.Sim;

namespace GOA.Game
{
    /// <summary>
    /// Somebody who plays a round of Rush without a hand on the screen: pushes something with a high number, works the miracle
    /// where people are, and takes a breath in between. For picking the villages of the day and setting their stars (SimBench),
    /// for tests, and for rounds that play themselves in the real game (DevTools). Players never see it.
    /// </summary>
    public sealed class Pretender
    {
        readonly float _breath, _care;
        readonly SeqRandom _dice;
        readonly List<Prop> _toys = new List<Prop>();
        float _wait;
        public int Pranks { get; private set; }
        public int Wonders { get; private set; }
        /// <summary>Seconds in which it would have pushed something, had anything had a number.</summary>
        public float Idle { get; private set; }

        /// <param name="breath">Seconds between two acts. Two is somebody who knows the village by heart, four is taking it easy.</param>
        /// <param name="care">How often they take the best there is, 0..1; otherwise anything will do.</param>
        /// <param name="dice">Another number, another round by the same person.</param>
        public Pretender(float breath, float care = 1, ulong dice = 7) { _breath = breath; _care = care; _dice = new SeqRandom(dice); }

        /// <summary>What it does now; null while it waits or when there is nothing worth doing.</summary>
        public PlayerInput Think(World w, bool charged, PowerType miracle, float dt)
        {
            if ((_wait -= dt) > 0) return null;
            _wait = 0.3f;
            bool careful = _dice.NextDouble() < _care;
            if (charged && Crowd(w, careful, out var at))
            {
                Wonders++; _wait = _breath;
                return PlayerInput.Miracle(miracle, at);
            }
            _toys.Clear();
            Prop best = null; int most = 0;
            foreach (var p in w.Props)
            {
                if (!World.IsToy(p.type) || World.Gathers(p.type) || p.state != 0) continue;
                int n = w.InReach(p);
                if (n < 1) continue;
                _toys.Add(p);
                if (n > most) { most = n; best = p; }
            }
            if (best == null) { Idle += _wait; return null; }
            if (!careful) best = _toys[_dice.Range(0, _toys.Count)];
            Pranks++; _wait = _breath;
            return PlayerInput.Nudge(best.id, best.pos);
        }

        /// <summary>Where most people are together; without care, wherever somebody is.</summary>
        bool Crowd(World w, bool careful, out Vec2 at)
        {
            at = default; int most = careful ? 3 : 0;
            var all = new List<Vec2>();
            foreach (var c in w.Citizens) if (w.IsAwakeOutside(c)) all.Add(w.PositionNow(c));
            if (all.Count == 0) return false;
            if (!careful) { at = all[_dice.Range(0, all.Count)]; return true; }
            foreach (var p in all)
            {
                int n = 0;
                foreach (var o in all) if (Vec2.Distance(o, p) < 14) n++;
                if (n > most) { most = n; at = p; }
            }
            return most > 3;
        }

        /// <summary>A whole round without the game around it. <paramref name="seconds"/>: how long it took, from the first push to the end page.</summary>
        public RushRound Play(Rush.Village village, out float seconds) => Play(Begin(village), new RushRound(village, ""), out seconds);

        /// <summary>The village at the moment the round begins.</summary>
        public static World Begin(Rush.Village v)
        {
            var w = new World(v.seed, ScenarioDef.Rush);
            w.AdvanceTo(SimTime.StartOfDay(w.Time) + v.minute * SimTime.Minute);
            return w;
        }

        public RushRound Play(World w, RushRound round, out float seconds)
        {
            const float Step = 0.1f;
            var score = new ScoreKeeper();
            score.Use(round.Sheet);
            score.OnPoints += (e, p) => round.Reached(score.Combo);
            void Hear(SimEvent e) { if (!round.Over) score.Event(w, e, true); }
            w.OnEvent += Hear;
            double now = w.Time;
            seconds = 0;
            for (float idle = 0; !round.Over && idle < 5;)      // nobody anywhere near anything: there is no round
            {
                var act = round.TimeUp ? null : Think(w, score.Charged, round.Village.miracle, Step);
                if (act != null && w.Apply(act).ok) { round.Acted(now); if (World.IsMiracle(act.power)) score.Spend(); }
                if (round.Waiting) { idle += Step; continue; }
                now += RushRound.Pace * Step;
                seconds += Step;
                w.AdvanceTo((long)now);
                score.Tick(Step);
                round.Tick(now, score.Combo);
            }
            score.End();
            w.OnEvent -= Hear;
            return round;
        }
    }
}
