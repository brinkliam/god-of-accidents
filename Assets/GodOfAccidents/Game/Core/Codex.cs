using System.Collections.Generic;
using GOA.Sim;
using UnityEngine;

namespace GOA.Game
{
    /// <summary>
    /// A journal of the kinds of chain reaction the player has personally caused. Entries unlock only from events
    /// that genuinely trace back to a player intervention.
    /// </summary>
    public static class Codex
    {
        public struct Entry
        {
            public string id, title, blurb, hint; public SimEventType type;
            /// <summary>Which look of that event, when it matters.</summary>
            public Look look;
            /// <summary>Found by plain mischief: announced in passing, not with a fanfare.</summary>
            public bool prank;
        }

        public static readonly Entry[] All =
        {
            new Entry { id = "barrel", prank = true, hint = "Pull a barrel off the stack by the tavern, and roll it at somebody.", type = SimEventType.Tumble, look = Look.Fly, title = "Barrel Ride", blurb = "Up, over, and down. Mostly down." },
            new Entry { id = "goat", prank = true, hint = "Swing the goat gate by the pasture open. The goats run after your finger.", type = SimEventType.Tumble, look = Look.Butt, title = "Argument With a Goat", blurb = "The goat won." },
            new Entry { id = "melon", prank = true, hint = "Drop a melon on the road, and wait for somebody in a hurry.", type = SimEventType.Tumble, look = Look.Slip, title = "Slippery Slope", blurb = "One foot went to market. The other stayed home." },
            new Entry { id = "bonk", prank = true, hint = "Throw the shop sign, or let the crow drop something on a head.", type = SimEventType.Tumble, look = Look.Bonk, title = "Bonk", blurb = "The crow never misses." },
            new Entry { id = "domino", prank = true, hint = "Knock somebody over while others stand close by.", type = SimEventType.Tumble, look = Look.Fall, title = "Dominoes", blurb = "Everybody goes down together." },
            new Entry { id = "bees", prank = true, hint = "There is a beehive near the green. It should not be thrown.", type = SimEventType.Panic, look = Look.Bees, title = "Very Cross Bees", blurb = "They came out to discuss it." },
            new Entry { id = "ghost", prank = true, hint = "Pull a bedsheet off the line, and let go over somebody's head.", type = SimEventType.Panic, look = Look.Sheet, title = "The Ghost of Thistlewick", blurb = "It smelled of soap, but nobody stopped to think." },
            new Entry { id = "bell", prank = true, hint = "Pull the bell rope at the chapel.", type = SimEventType.Prank, look = Look.Bell, title = "For Whom the Bell Tolls", blurb = "Nobody. It was you." },
            new Entry { id = "laugh", prank = true, hint = "Make somebody fall in front of other people.", type = SimEventType.Laughter, title = "The Whole Village Laughed", blurb = "It is not kind, but it is funny." },
            new Entry { id = "shove", prank = true, hint = "Some people cannot bear to be laughed at.", type = SimEventType.Quarrel, title = "Funny, Is It?", blurb = "One laugh too many, and up went the sleeves." },
            new Entry { id = "strike", prank = true, hint = "Bowl over three with one push. A pebble keeps rolling.", type = SimEventType.Strike, title = "Strike!", blurb = "Three in one go." },
            new Entry { id = "froghat", prank = true, hint = "Work a miracle: frog rain.", type = SimEventType.Startled, look = Look.Frog, title = "A New Hat", blurb = "It is green, and it blinks." },
            new Entry { id = "dance", prank = true, hint = "Work a miracle: dance fever.", type = SimEventType.Miracle, look = Look.Dance, title = "Nobody Could Stand Still", blurb = "Feet first, then everything else." },
            new Entry { id = "star", prank = true, hint = "Work a miracle: a falling star.", type = SimEventType.Miracle, look = Look.Wonder, title = "The Night It Fell", blurb = "For one breath, nobody said anything at all." },
            new Entry { id = "stumble", hint = "Push a pebble into somebody's feet, or leave it where they walk.", type = SimEventType.Trip, title = "The Stumble", blurb = "A pebble in the right place is a kind of fate." },
            new Entry { id = "spill", hint = "Trip someone who is carrying something.", type = SimEventType.ItemDropped, title = "Fallen Treasures", blurb = "Something lost is something someone else will find." },
            new Entry { id = "spark", hint = "Put a gear, lens or book where a curious child will find it.", type = SimEventType.Spark, title = "A Spark of Wonder", blurb = "You woke a mind that would have slept forever." },
            new Entry { id = "mentor", hint = "Stop a curious child near the tinkerer or the scholar.", type = SimEventType.Apprenticeship, title = "The Master and the Apprentice", blurb = "A chance meeting became a lifetime of learning." },
            new Entry { id = "meeting", hint = "Lead somebody to somebody else with a light.", type = SimEventType.Meeting, title = "Strangers No More", blurb = "Two lives crossed because one paused." },
            new Entry { id = "friends", hint = "Help two villagers meet, then let them keep meeting.", type = SimEventType.Friendship, title = "Friends for Life", blurb = "They would have passed each other by. Now they save each other a seat." },
            new Entry { id = "love", hint = "Bring two unattached adults together with a glimmer.", type = SimEventType.Courtship, title = "Love at First Glimmer", blurb = "A glance, a laugh, a courtship." },
            new Entry { id = "wedding", hint = "A courtship you started may end at the chapel - give it time.", type = SimEventType.Marriage, title = "Bells Over the Vale", blurb = "A wedding no one would have attended - but for you." },
            new Entry { id = "newlife", hint = "A marriage you caused, and a few seasons.", type = SimEventType.Birth, title = "A Life Unwritten", blurb = "Someone now exists who never would have." },
            new Entry { id = "ember", hint = "A gust near the forge, or the tavern lantern after dark.", type = SimEventType.FireStarted, title = "The Ember's Path", blurb = "Wind, spark, thatch. You know how this goes." },
            new Entry { id = "ash", hint = "Let a fire you started run its course.", type = SimEventType.BuildingDestroyed, title = "Ashes", blurb = "Some things cannot be unburned." },
            new Entry { id = "hero", hint = "Start a fire somewhere brave villagers can reach it.", type = SimEventType.Heroism, title = "The Unlikely Hero", blurb = "Courage needs an occasion. You provided one." },
            new Entry { id = "rescue", hint = "Shove the hay cart while someone is on the chapel lane.", type = SimEventType.Rescue, title = "Out of Harm's Way", blurb = "A runaway cart, a brave shove." },
            new Entry { id = "well", hint = "The hay cart rolls toward the green... and the well.", type = SimEventType.WellBroken, title = "The Day the Well Broke", blurb = "Every household walked to the river. Paths crossed." },
            new Entry { id = "hunger", hint = "Spill enough food and the market notices.", type = SimEventType.Scarcity, title = "Dear Bread", blurb = "Scarcity makes some people poor and others powerful." },
            new Entry { id = "fortune", hint = "Make sure a merchant's goods end up in the right hands.", type = SimEventType.MerchantFortune, title = "A Fortune Made", blurb = "One family's loss, another's ledger." },
            new Entry { id = "politics", hint = "Change who is liked and respected before an election.", type = SimEventType.Election, title = "The Accidental Elder", blurb = "The vale chose a leader you made possible." },
            new Entry { id = "law", hint = "An Elder you helped choose may change the rules.", type = SimEventType.PolicyChange, title = "A New Law", blurb = "Small causes, written into law." },
            new Entry { id = "invention", hint = "A sparked mind, a mentor, and years of work.", type = SimEventType.Invention, title = "The Invention", blurb = "History bends around a single idea." },
            new Entry { id = "era", hint = "Inventions and growth together move the vale into a new age.", type = SimEventType.EraChange, title = "A New Age", blurb = "The whole vale looks different now." },
        };

        /// <summary>The picture on its medal.</summary>
        public static string Icon(string id) => id switch
        {
            "bees" => "bee", "shove" => "bang", "strike" => "pins", "froghat" => "frog", "star" => "comet", "stumble" => "nudge", "spill" => "bag", "spark" => "bulb",
            "mentor" => "hammer", "meeting" => "beckon", "love" => "heart", "wedding" => "rings", "newlife" => "baby", "ember" => "flame", "ash" => "ruin", "hero" => "shield",
            "rescue" => "cart", "hunger" => "bread", "fortune" => "coins", "politics" => "crown", "law" => "paper", "invention" => "gear", "era" => "hourglass",
            _ => id,
        };

        /// <summary>Found, and not looked at in the codex yet.</summary>
        public static bool IsNew(string id) => IsFound(id) && System.Array.IndexOf(PlayerPrefs.GetString("goa_codex_seen", "").Split(','), id) < 0;
        public static void Seen() { if (!_pretending) PlayerPrefs.SetString("goa_codex_seen", string.Join(",", Found)); }

        static HashSet<string> _found;
        static bool _pretending;

        /// <summary>As if nothing had been found yet. From here on nothing is written down: for trying things out.</summary>
        public static void Pretend() { _found = new HashSet<string>(); _pretending = true; }

        static HashSet<string> Found
        {
            get
            {
                if (_found != null) return _found;
                _found = new HashSet<string>(PlayerPrefs.GetString("goa_codex", "").Split(new[] { ',' }, System.StringSplitOptions.RemoveEmptyEntries));
                return _found;
            }
        }

        public static bool IsFound(string id) => Found.Contains(id);
        public static int FoundCount => Found.Count;

        /// <summary>Returns the newly unlocked entry, if any.</summary>
        public static Entry? Consider(SimEvent e)
        {
            if (e.roots.Length == 0) return null;
            foreach (var en in All)
            {
                if (en.type != e.type || (en.look != Look.None && en.look != e.look) || Found.Contains(en.id)) continue;
                Found.Add(en.id);
                if (!_pretending) PlayerPrefs.SetString("goa_codex", string.Join(",", Found));
                return en;
            }
            return null;
        }
    }
}
