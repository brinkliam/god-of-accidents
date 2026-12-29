using System;
using System.Collections.Generic;
using GOA.Sim;
using UnityEngine;

namespace GOA.Game
{
    /// <summary>One thing a villager would dearly like to see happen.</summary>
    public sealed class Wish
    {
        public int wisher, other = -1;
        public string text, how;
        public int points;
        /// <summary>What to look at when the player asks to be shown.</summary>
        public int toyId = -1;
        public PowerType? power;
        public Func<World, SimEvent, bool> granted;
        public float until;
    }

    /// <summary>
    /// Villagers ask for things, one at a time, and only for what can be done at that moment with what the player has.
    /// Wishes give a direction to a village without goals; ignoring them costs nothing.
    /// </summary>
    public sealed class WishBook
    {
        public Wish Current { get; private set; }
        /// <summary>How many real seconds before the next wish.</summary>
        float _wait = 25f;
        int _last = -1, _turn;

        public event Action<Wish> OnWish;
        public event Action<Wish> OnGranted;

        public void Clear(float wait = 25f) { Current = null; _wait = wait; }

        /// <summary>The player would rather have another one.</summary>
        public void Dismiss() { Current = null; _wait = 12f; }

        static bool Has(SimEvent e, int id) => Array.IndexOf(e.actors, id) >= 0;
        static bool Mine(SimEvent e) => e.roots.Length > 0;

        public void Event(World w, SimEvent e)
        {
            if (Current == null || !Current.granted(w, e)) return;
            var done = Current;
            Current = null;
            _wait = 18f;
            Profile.Data.wishes++;
            Profile.Touch();
            Today.Add(Today.Count.Wish);
            OnGranted?.Invoke(done);
        }

        public void Tick(World w, ScoreKeeper score, float dt)
        {
            if (!w.Mischief) { Current = null; return; }
            if (Current != null)
            {
                var c = w.GetCitizen(Current.wisher);
                var o = Current.other >= 0 ? w.GetCitizen(Current.other) : null;
                bool gone = c == null || !c.IsActive || (Current.other >= 0 && (o == null || !o.IsActive));
                if (gone || Time.unscaledTime > Current.until) { Current = null; _wait = 10f; }
                return;
            }
            _wait -= dt;
            if (_wait > 0) return;
            _wait = 6f;   // nobody about: look again shortly
            Current = Think(w, score);
            if (Current == null) return;
            Current.until = Time.unscaledTime + 300f;
            OnWish?.Invoke(Current);
        }

        /// <summary>Somebody in the open, awake, who lives here and has not just had a wish.</summary>
        static List<Citizen> About(World w, int not)
        {
            var l = new List<Citizen>();
            foreach (var c in w.Citizens) if (c.id != not && !c.offMapResident && w.IsAwakeOutside(c) && c.AgeYears(w.Time) >= 8) l.Add(c);
            return l;
        }

        static Prop Toy(World w, PropType type)
        {
            foreach (var p in w.Props) if (p.type == type && p.active && p.state == 0) return p;
            return null;
        }

        Wish Think(World w, ScoreKeeper score)
        {
            var about = About(w, _last);
            if (about.Count < 3) return null;
            // go round the kinds of wish so that the same one never comes twice in a row
            int pick = UnityEngine.Random.Range(0, about.Count);
            var c = about[pick];
            _last = c.id;
            for (int k = 0; k < 9; k++)
            {
                var wish = Make(w, score, c, about, (_turn + k) % 9);
                if (wish == null) continue;
                _turn = (_turn + k + 1) % 9;
                wish.wisher = c.id;
                wish.points = Profile.Prize(wish.points);
                return wish;
            }
            return null;
        }

        static string One(int seed, params string[] of) => of[Mathf.Abs(seed) % of.Length];

        Wish Make(World w, ScoreKeeper score, Citizen c, List<Citizen> about, int kind)
        {
            int s = c.id + _turn;
            switch (kind)
            {
                case 0:
                {
                    // somebody has it coming
                    Citizen o = null;
                    foreach (var x in about) if (x.id != c.id && x.AgeYears(w.Time) >= 14 && (o == null || c.Rel(x.id)?.affinity < (c.Rel(o.id)?.affinity ?? 0))) o = x;
                    if (o == null) return null;
                    int id = o.id;
                    return new Wish { other = id, points = 150, text = One(s, $"Somebody should take {o.firstName} down a peg.", $"{o.firstName} has been insufferable all week.", $"Just once, I would like to see {o.firstName} fall over."), how = $"Knock {o.Name} off their feet. Roll something at them, or throw it.", power = PowerType.Drop, granted = (_, e) => Mine(e) && ScoreKeeper.IsFall(e) && e.actors.Length > 0 && e.actors[0] == id };
                }
                case 1:
                    return new Wish { points = 120, text = One(s, "It has been a dull week. I could do with a good laugh.", "Nobody laughs in the street any more.", "My cheeks have forgotten how to smile."), how = "Make somebody fall where other people can see it.", granted = (_, e) => Mine(e) && e.type == SimEventType.Laughter };
                case 2:
                {
                    var t = Toy(w, PropType.GoatGate);
                    if (t == null) return null;
                    return new Wish { points = 150, toyId = t.id, power = PowerType.Nudge, text = One(s, "Those goats look bored to tears.", "I have a feeling about that goat gate."), how = "Swing the goat gate by the pasture open.", granted = (ww, e) => Mine(e) && e.type == SimEventType.Prank && Today.ToyAt(ww, e)?.type == PropType.GoatGate };
                }
                case 3:
                {
                    // two people who hardly know each other
                    Citizen o = null;
                    foreach (var x in about)
                        if (x.id != c.id && x.AgeYears(w.Time) >= 14 && c.AgeYears(w.Time) >= 14 && !w.AreFamily(c, x) && (c.Rel(x.id)?.affinity ?? 0) < 15 && Vec2.Distance(w.PositionNow(c), w.PositionNow(x)) < World.BeckonRange - 8) { o = x; break; }
                    if (o == null) return null;
                    int id = o.id, me = c.id;
                    return new Wish { other = id, points = 150, power = PowerType.Distract, text = One(s, $"I never know how to start talking to {o.firstName}.", $"I wonder what {o.firstName} is really like."), how = $"Light: put your finger beside {c.firstName}, lead them to {o.firstName}, and let go.", granted = (_, e) => Mine(e) && Has(e, me) && Has(e, id) && (e.type == SimEventType.Meeting || e.type == SimEventType.Friendship || e.type == SimEventType.Courtship) };
                }
                case 4:
                {
                    var t = Toy(w, PropType.ChapelBell);
                    if (t == null) return null;
                    return new Wish { points = 150, toyId = t.id, power = PowerType.Nudge, text = One(s, "The bell once rang by itself, you know. Nobody believes me.", "Something ought to happen at the chapel for once."), how = "Pull the bell rope at the chapel.", granted = (_, e) => Mine(e) && e.look == Look.Bell };
                }
                case 5:
                    return new Wish { points = 220, text = One(s, "I dreamed that three people fell over at once.", "They say misfortunes come in threes. I have never seen it."), how = "Bowl over three people with one push. A pebble keeps rolling, and so does a barrel.", granted = (_, e) => Mine(e) && e.type == SimEventType.Strike };
                case 6:
                {
                    if (!score.Charged) return null;
                    return new Wish { points = 180, power = PowerType.FrogRain, text = One(s, "Grandmother spoke of a rain of frogs. We all laughed.", "It never rains anything interesting here."), how = "Use your miracle: frog rain.", granted = (ww, e) => e.type == SimEventType.Intervention && e.power == PowerType.FrogRain };
                }
                case 7:
                {
                    int me = c.id;
                    return new Wish { points = 160, power = PowerType.Drop, text = One(s, "If only something would fall out of the sky for me.", "I have been waiting for a sign from above."), how = $"Throw something at {c.firstName}'s head, or let the crow drop something on it.", granted = (_, e) => Mine(e) && Has(e, me) && e.look == Look.Bonk };
                }
                default:
                {
                    var t = Toy(w, PropType.Laundry);
                    if (t == null) return null;
                    return new Wish { points = 160, toyId = t.id, power = PowerType.Nudge, text = One(s, "This village could use a ghost.", "I would give a week's bread to see a real ghost."), how = "Pull a bedsheet off the line, and let go over somebody's head.", granted = (_, e) => Mine(e) && e.look == Look.Sheet };
                }
            }
        }
    }
}
