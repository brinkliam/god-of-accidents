using System.Collections.Generic;
using GOA.Sim;

namespace GOA.Game
{
    /// <summary>
    /// The morning paper: what the village makes of everything that went wrong the day before. It is written from the
    /// ledger alone, so the same day always gives the same paper. Nobody in Thistlewick ever suspects a god.
    /// </summary>
    public static class Gazette
    {
        /// <summary>Everything that came of one act of the player's.</summary>
        public sealed class Story
        {
            public SimEvent act, best;                       // what they did, and the biggest thing it led to
            public int worth, fell;
            public readonly List<int> fallen = new List<int>();
            public string head = "", text = "", icon = "paper";
        }

        public sealed class Paper
        {
            public string date = "";
            public int number, toppled, laughs;
            /// <summary>The lead first, then the small ones. Never empty.</summary>
            public readonly List<Story> stories = new List<Story>();
            public bool Quiet => stories[0].act == null;

            // how the player did, filled in by the session
            public int points, longest, stars, bonus;
            public bool best, waited, doubled;
        }

        /// <summary>The paper comes out when the village gets up.</summary>
        public const long Hour = 7 * SimTime.Hour;

        /// <summary>Which paper covers a time: goes up by one every morning.</summary>
        public static long DayOf(long time) => (time - Hour + SimTime.Day) / SimTime.Day;

        /// <summary>What earns all three stars. It rises with the rank, so that a good day stays something to be proud of.</summary>
        public static int Par(int rank) => 3000 + (rank <= 14 ? 2200 * rank : 2200 * 14 + 600 * (rank - 14));
        public static int Stars(int points, int rank)
        {
            float u = points / (float)Par(rank);
            return u >= 1 ? 3 : u >= 0.45f ? 2 : u >= 0.12f ? 1 : 0;
        }
        public static int Bonus(int stars) => stars == 3 ? Profile.Prize(250) : stars == 2 ? Profile.Prize(100) : stars == 1 ? Profile.Prize(40) : 0;

        const int Columns = 3;

        /// <summary>The paper about everything between two times.</summary>
        public static Paper Write(World w, long from, long to)
        {
            var paper = new Paper { date = $"{SimTime.SeasonOf(to)} {SimTime.DayOfSeason(to)}, year {SimTime.Year1(to)}", number = (int)DayOf(to) - 1 };
            var by = new Dictionary<int, Story>();
            var all = w.Ledger.Events;
            int first = all.Count;
            while (first > 0 && all[first - 1].time >= from) first--;
            for (int i = first; i < all.Count && all[i].time < to; i++)
            {
                var e = all[i];
                int root = e.IsIntervention ? e.id : e.roots.Length > 0 ? e.roots[e.roots.Length - 1] : -1;
                if (root < first) continue;                  // nothing of the player's, or yesterday's news
                if (!by.TryGetValue(root, out var s)) by[root] = s = new Story { act = w.Ledger.Get(root) };
                if (e.id == root) continue;
                int worth = ScoreKeeper.Worth(e);
                s.worth += worth;
                if (e.type == SimEventType.Laughter) paper.laughs++;
                if (ScoreKeeper.IsFall(e))
                {
                    s.fell++; paper.toppled++;
                    if (e.actors.Length > 0 && !s.fallen.Contains(e.actors[0])) s.fallen.Add(e.actors[0]);
                }
                else if (s.best == null || worth > ScoreKeeper.Worth(s.best)) s.best = e;
            }
            var list = new List<Story>(by.Values);
            list.Sort((a, b) => a.worth != b.worth ? b.worth.CompareTo(a.worth) : a.act.id.CompareTo(b.act.id));
            foreach (var s in list)
            {
                if (paper.stories.Count >= Columns || (s.worth < 20 && paper.stories.Count > 0)) break;
                Tell(w, s);
                // two pranks with the same toy are one story too many
                if (!paper.stories.Exists(o => o.head == s.head)) paper.stories.Add(s);
            }
            if (paper.stories.Count == 0 || paper.stories[0].worth < 20) { paper.stories.Clear(); paper.stories.Add(Nothing(paper.number)); }
            return paper;
        }

        /// <summary>What it says under the picture.</summary>
        public static string Caption(long time)
        {
            string at = $"{(int)SimTime.HourOfDay(time):00}:{time % SimTime.Hour / SimTime.Minute:00}";
            return One((int)(time / SimTime.Minute), $"The scene at {at}. The photographer is well.", $"{at}, seen by our photographer, who was running.", $"Taken at {at} from behind a hedge.",
                $"{at}. Our photographer could have helped, but had both hands full.", $"The moment at {at} that nobody admits to.");
        }

        static string One(int id, params string[] of) => of[(id & 0x7fffffff) % of.Length];

        static readonly string[] Numbers = { "nobody", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve" };
        static string Number(int n) => n < Numbers.Length ? Numbers[n] : n.ToString();
        static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);

        /// <summary>"Bram Miller, Osk Tanner and three others".</summary>
        static string Who(World w, Story s)
        {
            string Name(int i) => w.GetCitizen(s.fallen[i])?.Name ?? "a stranger";
            int n = s.fallen.Count;
            if (n == 0) return "Somebody";
            if (n == 1) return Name(0);
            if (n == 2) return Name(0) + " and " + Name(1);
            if (n == 3) return Name(0) + ", " + Name(1) + " and " + Name(2);
            return Name(0) + ", " + Name(1) + " and " + Number(n - 2) + " others";
        }

        /// <summary>The deadpan last line: everybody has a theory, and all of them are wrong.</summary>
        static string Blame(int id) => One(id * 7 + 3,
            "The council blames the wind.", "The council blames the council.", "Nobody saw anything, all of them insist.", "\"These things happen,\" says the elder.",
            "An inquiry has been promised.", "A cat is being questioned.", "Foul play is ruled out.", "Everybody has agreed not to talk about it, at length.");

        /// <summary>Puts a story into words.</summary>
        static void Tell(World w, Story s)
        {
            int id = s.act.id, n = s.fell;
            string who = Who(w, s), down = Number(n), Down = down.ToUpperInvariant();
            bool plural = s.fallen.Count != 1;
            void Say(string icon, string head, string text) { s.icon = icon; s.head = head; s.text = text; }

            // what changes the village comes before what merely bruises it
            var b = s.best;
            if (b != null)
                switch (b.type)
                {
                    case SimEventType.Invention: case SimEventType.EraChange: case SimEventType.Marriage: case SimEventType.Birth: case SimEventType.Election:
                    case SimEventType.PolicyChange: case SimEventType.BuildingDestroyed: case SimEventType.WellBroken: case SimEventType.Apprenticeship: case SimEventType.Courtship:
                        Say(Picture(b.type), b.title.TrimEnd('.', '!').ToUpperInvariant(), (b.detail.Length > 0 ? b.detail : "The whole village is talking about it.") + " " + One(id, "It all began with an accident.", "Funny how things turn out."));
                        return;
                }

            switch (s.act.power)
            {
                case PowerType.FrogRain: Say("frog", One(id, "IT RAINED FROGS", "FROGS, WITH SUNNY SPELLS"), n > 0 ? $"{Capital(down)} fell over them. The frogs are fine. Umbrellas are sold out." : "Small green ones, mostly. The frogs are fine. Umbrellas are sold out."); return;
                case PowerType.DanceFever: Say("dance", One(id, "VILLAGE DANCES, CAN'T SAY WHY", "FEET ACT ALONE"), "Work stopped, dignity too. \"I don't even like music,\" says one of the dancers."); return;
                case PowerType.CoinShower: Say("coins", One(id, "MONEY FALLS FROM SKY", "SILVER LINING FOUND"), n > 0 ? $"{Capital(down)} hurt themselves being generous to themselves. The council would like it back." : "Everybody helped to pick it up. The council would like it back."); return;
                case PowerType.Tremor: Say("tremor", n > 3 ? $"GROUND HOPS, {Down} FALL" : "GROUND GIVES A HOP", "Every cup in the village has moved one shelf down. " + Blame(id)); return;
                case PowerType.ShootingStar: Say("comet", One(id, "STAR FALLS, MISSES EVERYBODY", "HEAVENS DROP SOMETHING"), "Those who saw it are walking into things. Those who didn't are pretending they did."); return;
                case PowerType.Stampede: Say("stampede", n > 0 ? $"STAMPEDE FLATTENS {Down}" : "STAMPEDE!", n > 0 ? $"{who} met the livestock all at once. The goats have declined to comment." : "The livestock came through the village and out the other side. The goats have declined to comment."); return;
                case PowerType.Gust:
                    Say("gust", n > 1 ? $"WIND KNOCKS DOWN {Down}" : One(id, "HATS OFF, SAYS WIND", "A FRESH BREEZE, WE THINK"), n > 0 ? $"{who} {(plural ? "were" : "was")} blown over on a perfectly calm day. {Blame(id)}" : "Several hats are still at large. " + Blame(id));
                    return;
                case PowerType.Beckon: Say("beckon", One(id, "STRANGERS TALK, SHOCKING BOTH", "\"I JUST FELT LIKE WALKING OVER\""), "Neither can say who started it. They got on rather well."); return;
                case PowerType.Distract when b != null && (b.type == SimEventType.Meeting || b.type == SimEventType.Friendship):
                    Say("beckon", One(id, "FOLLOWED A LIGHT, FOUND A FRIEND", "LIGHT GOES OUT, TALK GOES ON"), "It went out just as they arrived, both of them say. They got on rather well."); return;
                case PowerType.Distract: Say("distract", One(id, "VILLAGER STARES AT NOTHING, SEES EVERYTHING", "SOMETHING SHINY SEEN"), n > 0 ? $"{who} found the ground without looking for it." : "It was gone before anybody else could look."); if (n > 0) s.head = "EYES UP, FACE DOWN"; return;
                case PowerType.Drop: Say("drop", One(id, "CROW DELIVERS", "BIRD DROPS SOMETHING, ON PURPOSE"), n > 0 ? $"{who} found it first, with a foot. {Blame(id)}" : "The crow gave no address. " + Blame(id)); return;
            }

            var thing = World.HeldIn(s.act) ?? Today.ToyAt(w, s.act)?.type;
            if (thing != null)
                switch (thing)
                {
                    case PropType.Pebble when n > 1: Say("nudge", One(id, $"ONE PEBBLE, {Down} BRUISES", $"PEBBLE BOWLS {Down}"), $"{who} never saw it coming, though it had not moved in years. {Blame(id)}"); return;
                    case PropType.GroundItem when n > 0: Say("drop", One(id, "IT CAME OUT OF NOWHERE", "LOST PROPERTY FINDS SOMEBODY"), $"{who} found it first, with a hat. The owner has not come forward."); return;
                    case PropType.Cart: Say("cart", n > 1 ? $"HAY CART TAKES {Down}" : "HAY CART LEAVES WITHOUT DRIVER", n > 0 ? $"{who} got out of the way too late. {Blame(id)}" : "It crossed the green at speed and greeted nobody. " + Blame(id)); return;
                    case PropType.Lantern: Say("flame", b != null && b.type == SimEventType.FireStarted ? "LANTERN LEAVES HOOK, STARTS FIRE" : "LANTERN LEAVES HOOK", n > 0 ? $"{who} saw the light, and then a good many more. {Blame(id)}" : "Nobody was holding it, says everybody. " + Blame(id)); return;
                    case PropType.Barrels:
                        if (n == 0) Say("barrel", "BARRELS GO FOR A WALK", "They rolled the length of the lane and met nobody. \"A pity,\" says the cooper, and then: \"I mean, good.\"");
                        else Say("barrel", n > 3 ? $"BARRELS FLOOR {Down}" : "RUNAWAY BARRELS", $"{who} went down like skittles. The cooper swears they were wedged. {Blame(id)}");
                        return;
                    case PropType.Beehive: Say("bee", One(id, "BEES!", "HIVE WALKS OUT ON VILLAGE"), n > 0 ? $"{who} left in a hurry and arrived in a heap. The honey is unharmed." : "Several people have discovered how fast they are. The honey is unharmed."); return;
                    case PropType.GoatGate: Say("goat", n > 1 ? $"GOATS {One(id, "BUTT", "TOPPLE")} {Down}" : "GOATS AT LARGE", (n > 0 ? $"{who} {(plural ? "were" : "was")} in the way. " : "They toured the village and ate a sign. ") + One(id, "The gate was definitely shut, says the farmer.", "The goats regret nothing.")); return;
                    case PropType.ChapelBell: Say("bell", One(id, "WHO RANG THE BELL?", "BELL RINGS, CROWD COMES, NOBODY KNOWS WHY"), n > 0 ? $"In the rush, {who} came to grief. The bell will not say." : "They stood about for a while, and then it became a party."); return;
                    case PropType.Laundry: Say("ghost", One(id, "GHOST SEEN ON WASHING DAY", "HAUNTED BEDSHEET AT LARGE"), n > 0 ? $"{who} fell over running from it. It smelled of soap." : "It was tall, white, and smelled of soap."); return;
                    case PropType.MelonStall: Say("melon", n > 1 ? $"MELONS CLAIM {Down}" : "MELONS EVERYWHERE", n > 0 ? $"{who} took the lane sitting down. The melons were ripe." : "The lane is closed to anybody with shoes."); return;
                    case PropType.ShopSign: Say("bonk", n > 0 ? "SIGN FINDS CUSTOMER" : "SHOP SIGN FALLS, MISSES EVERYBODY", n > 0 ? $"It landed on {who}. It says \"Mind Your Head\"." : "It says \"Mind Your Head\". Somebody did."); return;
                }

            if (b != null && b.type == SimEventType.CartRoll || s.act.title.Contains("chock")) { Say("cart", n > 1 ? $"HAY CART TAKES {Down}" : "HAY CART LEAVES WITHOUT DRIVER", n > 0 ? $"{who} got out of the way too late. {Blame(id)}" : "It crossed the green at speed and greeted nobody. " + Blame(id)); return; }
            if (s.act.title.Contains("lantern")) { Say("flame", "LANTERN SLIPS AT THE KETTLE", b != null && b.type == SimEventType.FireStarted ? "The porch burned a little. " + Blame(id) : "It is dented, and so is the porch. " + Blame(id)); return; }
            if (n > 0) { Say("nudge", n > 1 ? $"ONE PEBBLE, {Down} BRUISES" : "PEBBLE WINS", $"{who} never saw it coming, though it had not moved in years. {Blame(id)}"); return; }
            Say("nudge", b != null ? b.title.TrimEnd('.', '!').ToUpperInvariant() : "SOMETHING MOVED", b != null && b.detail.Length > 0 ? b.detail : Blame(id));
        }

        /// <summary>What stands in for a photograph when nobody took one.</summary>
        static string Picture(SimEventType type) => type switch
        {
            SimEventType.Invention => "gear", SimEventType.EraChange => "hourglass", SimEventType.Marriage => "rings", SimEventType.Birth => "baby", SimEventType.Election => "crown",
            SimEventType.PolicyChange => "paper", SimEventType.BuildingDestroyed => "ruin", SimEventType.WellBroken => "well", SimEventType.Apprenticeship => "hammer", SimEventType.Courtship => "heart",
            _ => "star",
        };

        /// <summary>For a day on which the god slept in.</summary>
        static Story Nothing(int number)
        {
            var s = new Story { icon = "moon" };
            s.head = One(number, "NOTHING HAPPENS", "ANOTHER FINE DAY", "TURNIP LARGER THAN EXPECTED", "NO ACCIDENTS, OFFICIALS WORRIED");
            s.text = One(number, "Thistlewick went to bed on time and unbruised. It was the talk of the evening.", "Not one person fell over. The healer is thinking of retiring.",
                "It weighs as much as a small goat. The small goat was not amused.", "\"It's too quiet,\" says the elder. \"Something is saving up.\"");
            return s;
        }
    }
}
