using System;
using System.Collections.Generic;

namespace GOA.Sim
{
    public class ScenarioDef
    {
        public string id = "sandbox";
        public string title = "Thistlewick Vale";
        public string subtitle = "A quiet valley. A thousand tiny accidents waiting to happen.";
        public string briefing = "";
        public ulong fixedSeed;            // 0 = player-chosen seed
        public float startEnergy = 8;          // worlds begin with a full well of divine energy
        public float maxEnergy = 8;
        public float energyRegenPerDay = 1.5f;
        public int ambientPerDay = 7;          // small natural mishaps per day (the world lives without you)
        public bool richLife = true;           // the full living village: 30+ life events, motives, town days, settlers
        public int lifePerDay = 18;            // life events per day when richLife (about one every 20-40 s of real play)
        public int growthCap = 55;             // settlers and the birth boost stop once the village is this big
        public float energyPerHourEarly = 1.6f; // continuous regeneration (per in-game hour) for the first days ...
        public float energyPerHourLate = 0.9f;  // ... and after
        public float chainEnergy = 0.5f;       // refund for each link of a chain reaction you started
        public int maxInterventions;       // 0 = unlimited
        public double naturalSparkRate = 0.0006;
        public bool onlyPlayerSparks;           // "left alone, she never builds a thing": every spark must trace back to you
        public bool lensFirstInNest;
        public int deadlineYear;           // challenge fails when this year begins (0 = none)
        public bool isChallenge;
        public bool isBonus;
        public bool isRush;                // a round against the clock: nobody goes on living here, and it is never saved
        public float toyRest = 1f;         // how much of their usual rest toys need before they can go off again

        public static readonly ScenarioDef Sandbox = new ScenarioDef();

        public static readonly ScenarioDef ForgottenGenius = new ScenarioDef
        {
            id = "forgotten_genius",
            title = "The Forgotten Genius",
            subtitle = "Wren Ashdown asks how everything works. Nobody ever answers.",
            briefing = "Wren is a curious orphan of nine. Left alone, she will grow up to plough her aunt's fields and never build a thing. " +
                       "Without touching her, give Wren the chance to invent something that changes the vale - within 20 years, using at most 3 interventions.",
            fixedSeed = 1207,
            startEnergy = 6, maxEnergy = 6, energyRegenPerDay = 0.75f,
            maxInterventions = 3, richLife = false, energyPerHourEarly = 0, energyPerHourLate = 0, chainEnergy = 0,
            naturalSparkRate = 0.0006, onlyPlayerSparks = true,
            deadlineYear = 21,
            isChallenge = true,
        };

        public static readonly ScenarioDef OnePebble = new ScenarioDef
        {
            id = "one_pebble",
            title = "One Pebble",
            subtitle = "One action. Change the fate of the vale.",
            briefing = "You have a single intervention. Make it count: cause a world-changing turning point (an invention, a new Elder, or a new era) " +
                       "that traces back to your one act, within 15 years.",
            fixedSeed = 4242,
            startEnergy = 2, maxEnergy = 2, energyRegenPerDay = 0,
            maxInterventions = 1, richLife = false, energyPerHourEarly = 0, energyPerHourLate = 0, chainEnergy = 0,
            deadlineYear = 16,
            isChallenge = true,
        };

        public static readonly ScenarioDef BonusFestival = new ScenarioDef
        {
            id = "bonus_festival",
            title = "Bonus: The Restless Year",
            subtitle = "Divine energy overflows. Meddle freely.",
            briefing = "A bonus world with abundant energy. Nothing to win - just see how far one village can be pushed.",
            fixedSeed = 777,
            startEnergy = 12, maxEnergy = 12, energyRegenPerDay = 6, ambientPerDay = 9, lifePerDay = 22, energyPerHourEarly = 2.4f, energyPerHourLate = 1.6f,
            isBonus = true,
        };

        /// <summary>
        /// The village of the day, for a round against the clock. The seed also decides the day of the year on which it
        /// begins, so that there are rounds in the snow and among falling leaves; and it never rains.
        /// </summary>
        public static readonly ScenarioDef Rush = new ScenarioDef
        {
            id = "rush",
            title = "Rush",
            subtitle = "One village, every toy ready, and the clock is ticking.",
            energyPerHourEarly = 10f, energyPerHourLate = 10f,      // one every three seconds of play
            toyRest = 0.1f,                                         // ready again as soon as their prank is over
            isRush = true,
        };

        public static readonly ScenarioDef[] All = { Sandbox, ForgottenGenius, OnePebble, BonusFestival, Rush };

        public static ScenarioDef Get(string id)
        {
            foreach (var s in All) if (s.id == id) return s;
            return Sandbox;
        }
    }

    public enum ChallengeState { None, InProgress, Won, Failed }

    public class ChallengeStatus
    {
        public ChallengeState state = ChallengeState.None;
        public string headline = "";
        public string detail = "";
        public int stars;
        public int winningEventId = -1;
        public readonly List<(string text, bool done)> steps = new List<(string, bool)>();
        /// <summary>How to make each step happen (same order as steps; may be empty).</summary>
        public readonly List<string> hints = new List<string>();
        public void Add(string text, bool done, string hint = "") { steps.Add((text, done)); hints.Add(hint); }
    }

    public static class Challenges
    {
        public static ChallengeStatus Evaluate(World w)
        {
            var s = new ChallengeStatus();
            if (w.Scenario.isRush) return s;    // the clock is all there is to think about
            switch (w.Scenario.id)
            {
                case "forgotten_genius": ForgottenGenius(w, s); break;
                case "one_pebble": OnePebble(w, s); break;
                default: OptionalGoals(w, s); break;
            }
            return s;
        }

        /// <summary>Light, optional direction for sandbox worlds. Never wins or fails anything.
        /// A ladder of fifteen: the first ones are for the hands, and each comes with a tip on how to make it happen.</summary>
        static void OptionalGoals(World w, ChallengeStatus s)
        {
            s.state = ChallengeState.None;
            s.headline = "Optional goals - play however you like.";
            bool chain3 = false, chain6 = false, meet = false, spark = false, friends = false, romance = false, apprentice = false, invention = false, strike = false, butted = false;
            int held = 0, kinds = 0;       // which kinds of things have been in the player's hands, and how many
            foreach (var e in w.Ledger.Events)
            {
                if (e.type == SimEventType.Invention) invention = true;
                if (e.IsIntervention && kinds < Grabs && World.HeldIn(e) is PropType had && (held & (1 << (int)had)) == 0) { held |= 1 << (int)had; kinds++; }
                if (e.roots.Length == 0) continue;
                if (e.type == SimEventType.Strike) strike = true;
                if (e.look == Look.Butt) butted = true;
                if (e.depth >= 3) chain3 = true;
                if (e.depth >= 6) chain6 = true;
                if (e.type == SimEventType.Meeting) meet = true;
                if (e.type == SimEventType.Spark) spark = true;
                if (e.type == SimEventType.Friendship) friends = true;
                if (e.type == SimEventType.Courtship || e.type == SimEventType.Marriage) romance = true;
                if (e.type == SimEventType.Apprenticeship) apprentice = true;
            }
            s.Add("Cause your first accident", w.InterventionCount > 0,
                "Hold a pebble or a barrel and push it into somebody's way. That is all it takes.");
            s.Add("Bowl three people over with one push", strike,
                "Find three who stand close together, on the square or on the green. Hold a pebble or a barrel, take a run-up, and let go with a flick.");
            s.Add("Let the goats loose on somebody", butted,
                "Hold the gate of the goat pasture, in the south-east, and swing it open. The goats run after your finger: lead them to somebody.");
            s.Add($"Grab {Grabs} different kinds of things", kinds >= Grabs,
                $"{(kinds == 0 ? "" : $"That is {kinds} so far. ")}Pebbles, barrels, melons, the washing, the beehive, the shop sign, the goat gate, the bell rope, the hay cart, the tavern lantern: hold it, and see what it does.");
            s.Add("Start a chain reaction three links long", chain3,
                "Roll a barrel or throw a melon at somebody where others can see it: they go down, and the others laugh. Or shove the hay cart down the lane into the well, and wait for the builders next morning.");
            s.Add("Bring two strangers together", meet,
                "Pick the Light and put your finger down beside a villager. Lead them to somebody they don't know, and let go there.");
            s.Add("Turn a meeting you caused into a friendship", friends,
                "Lead the same two people together again with the Light. Two good talks make friends.");
            s.Add("Wake a spark of wonder in a young mind", spark,
                "Lead a Curious child to the tinkerer or a scholar with the Light (tap villagers to see who is Curious).");
            s.Add("Grow the hamlet into a village", w.Era >= Era.Village,
                "Reach 40 people or one invention. Speed time up with the fast-forward button.");
            s.Add("Kindle a romance", romance,
                "Lead one single grown-up to another of about the same age with the Light (tap a villager to see if they're single). Romantic ones fall fastest. If nothing sparks, bring the same two together again: it grows on them.");
            s.Add("Set a youngster on a new path (an apprenticeship)", apprentice,
                "Lead a Curious youngster (7-19) with the Light to the tinkerer or a scholar who is Kind, Curious or lonely.");
            s.Add("A chain reaction six links long", chain6,
                "On a dry night, once the tavern has emptied (about 11pm), take its lantern off the hook and let it drop on the porch. Then swipe the Wind from the tavern toward the nearest cottage. Watch the fire, the rebuilding and the toasts that follow.");
            s.Add("A village of 50 souls", w.Population >= 50,
                "Weddings and full bellies grow families. Kindle a romance or two, then let the seasons turn.");
            s.Add("See an invention change the vale", invention,
                "Get a youngster an apprenticeship, then speed time up: in a few years they build something.");
            s.Add("Grow the village into a market town", w.Era >= Era.Town,
                "Two inventions and 40 people, or one invention and 55 people.");
            int done = 0; foreach (var st in s.steps) if (st.done) done++;
            if (done == s.steps.Count) s.headline = "Every goal reached. The vale is yours to play with.";
        }

        const int Grabs = 6;

        static int Stars(World w)
        {
            int n = w.InterventionCount;
            return n <= 1 ? 3 : n == 2 ? 2 : 1;
        }

        static void ForgottenGenius(World w, ChallengeStatus s)
        {
            var wren = w.FindCitizen("Wren Ashdown");
            s.state = ChallengeState.InProgress;
            if (wren == null) { s.state = ChallengeState.Failed; s.headline = "Wren is missing from this world."; return; }
            bool spark = wren.marks.ContainsKey("spark:engineering") || wren.marks.ContainsKey("spark:optics") || wren.marks.ContainsKey("spark:letters");
            bool mentor = false;
            foreach (var r in wren.relations.Values) if (r.kind == RelationKind.Mentor) mentor = true;
            bool trade = wren.occupation == Occupation.Tinkerer || wren.occupation == Occupation.Scholar;
            // an early, reachable first step: anything the player does that reaches Wren counts
            bool touched = false;
            foreach (var e in w.Ledger.Events)
                if (e.roots.Length > 0 && Array.IndexOf(e.actors, wren.id) >= 0) { touched = true; break; }
            s.Add("Catch Wren's eye with something new", touched || spark,
                "Beckon someone over to Wren, Distract her, or have the crow Drop its trinket beside her.");
            s.Add("Wren feels a spark of wonder", spark,
                "Beckon Wren over to Ambrose the tinkerer (or Ambrose over to Wren).");
            string guide = null;
            if (!spark && w.InterventionCount < w.Scenario.maxInterventions)
            {
                double h = SimTime.HourOfDay(w.Time);
                guide = h < 15 ? $"Ambrose the tinkerer passes the green around 15:00 (in {15 - h:0.0} h). Be ready to Distract him near Wren."
                           : h < 17 ? "Ambrose is out walking now. Watch for the violet marker near Wren."
                           : "Tomorrow afternoon, Ambrose walks past the green again.";
            }
            s.Add("Someone takes her seriously (an apprenticeship, a calling)", mentor || trade,
                "Bringing Wren and Ambrose together can win her an apprenticeship. One Beckon may do it all.");
            s.Add($"Wren masters her craft (craft {wren.craft:0}, lore {wren.lore:0})", wren.craft >= 42 || wren.lore >= 38,
                "This takes years. Speed time up and let her learn.");
            SimEvent win = null;
            foreach (var e in w.Ledger.Events)
                if (e.type == SimEventType.Invention && Array.IndexOf(e.actors, wren.id) >= 0) { win = e; break; }
            s.Add("Wren invents something that changes the vale", win != null,
                "Once she is skilled, an invention follows. Keep fast-forwarding.");
            if (win != null)
            {
                s.state = ChallengeState.Won;
                s.stars = Stars(w);
                s.winningEventId = win.id;
                s.headline = $"{win.title}!";
                s.detail = $"Using {w.InterventionCount} intervention{(w.InterventionCount == 1 ? "" : "s")}, you gave the forgotten genius her chance.";
                return;
            }
            if (!wren.IsActive) { s.state = ChallengeState.Failed; s.headline = wren.alive ? "Wren has left the vale." : "Wren's story ended too soon."; return; }
            if (SimTime.Year1(w.Time) >= w.Scenario.deadlineYear) { s.state = ChallengeState.Failed; s.headline = "Twenty years pass. Wren never builds a thing."; return; }
            s.headline = (guide != null ? guide + "\n" : "") + $"Year {SimTime.Year1(w.Time)} of 20 - interventions used {w.InterventionCount}/{w.Scenario.maxInterventions}";
        }

        static void OnePebble(World w, ChallengeStatus s)
        {
            s.state = ChallengeState.InProgress;
            SimEvent win = null;
            foreach (var e in w.Ledger.Events)
                if (e.magnitude >= 4 && e.roots.Length > 0 && (e.type == SimEventType.Invention || e.type == SimEventType.Election || e.type == SimEventType.EraChange)) { win = e; break; }
            s.Add("Make your one intervention", w.InterventionCount > 0,
                "Choose carefully. Beckoning a Curious child to the tinkerer can set off years of change.");
            s.Add("A world-changing turning point traces back to it", win != null,
                "An invention, a new Elder or a new era. Speed time up and watch your thread grow.");
            if (win != null)
            {
                s.state = ChallengeState.Won; s.stars = 3; s.winningEventId = win.id;
                s.headline = win.title;
                s.detail = "One act. One altered history.";
                return;
            }
            if (SimTime.Year1(w.Time) >= w.Scenario.deadlineYear) { s.state = ChallengeState.Failed; s.headline = "Fifteen years pass. History shrugs."; return; }
            s.headline = $"Year {SimTime.Year1(w.Time)} of 15";
        }
    }
}
