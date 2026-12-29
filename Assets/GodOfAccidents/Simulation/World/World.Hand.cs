using System;

namespace GOA.Sim
{
    /// <summary>What becomes of something that the player has got hold of.</summary>
    public enum HandStep
    {
        /// <summary>It is picked up, taken from its place, pulled or swung open. From here on it is the player's.</summary>
        Lift = 0,
        /// <summary>It runs into somebody, or lands on them.</summary>
        Person = 1,
        /// <summary>It runs into something else that can go off.</summary>
        Thing = 2,
        /// <summary>It lies still, or breaks where it lands.</summary>
        Rest = 3,
        /// <summary>A light leads somebody: they come after it, to where it is now.</summary>
        Lead = 4,
        /// <summary>The light goes out beside somebody else, and there the two of them stand.</summary>
        Bring = 5,
        /// <summary>A miracle is led on, to where the finger is now (World.Called.cs).</summary>
        Steer = 6,
    }

    /// <summary>
    /// The player's own hand. How a thing is held, rolls, flies and bounces is not the simulation's business: that happens in
    /// front of the player and in the player's time, picture by picture (Game/Control/Hand.cs and Roller.cs). The village only
    /// gets to know what comes of it, each time as a recorded input: it was picked up, it ran into somebody, it came to rest.
    /// So a history with a thousand throws in it can still be lived again exactly.
    /// One throw is one act, however much it leads to: everything until the thing is picked up again goes back to the same
    /// event, and that is only written down once something has come of it. It costs nothing, and earns no energy either.
    /// </summary>
    public sealed partial class World
    {
        // what Prop.state says of a pebble, a trinket or the hay cart (0: it lies or stands there like any other)
        const int OnItsWay = 1;     // in the hand, or rolling
        const int LeftThere = 2;    // a pebble or a trinket lies where the player left it, and nothing has come of that yet

        /// <summary>A toy that has been taken by hand: its state is this and how many pieces of it are gone.</summary>
        public const int ByHand = 10;

        /// <summary>From this speed on (metres a second, as the player sees them) nobody merely stumbles.</summary>
        public const float BowledSpeed = 8f;
        /// <summary>From this speed on the hay cart doesn't survive a wall.</summary>
        public const float CrashSpeed = 7f;
        /// <summary>People are drawn hurrying back to where they belong after a fall: this far from there they can still be hit.</summary>
        const float HitReach = 9f;
        /// <summary>How far somebody lets a light lead them at a time.</summary>
        public const float LeadReach = 45f;

        /// <summary>How many pieces of a toy there are to take, one at a time. None: it stays where it is, and is pulled or swung.</summary>
        public static int Pieces(PropType t) => t switch
        {
            PropType.Barrels => 6, PropType.MelonStall => 17, PropType.Laundry => 4, PropType.Beehive => 1, PropType.ShopSign => 1, _ => 0,
        };

        /// <summary>How many of them are gone.</summary>
        public static int Taken(Prop p) => !IsToy(p.type) || p.state == 0 ? 0 : p.state > ByHand ? Math.Min(Pieces(p.type), p.state - ByHand) : Pieces(p.type);

        /// <summary>Whether there is something to get hold of.</summary>
        public bool CanLift(Prop p)
        {
            if (!Mischief || p == null || !p.active) return false;
            switch (p.type)
            {
                case PropType.Pebble: case PropType.GroundItem: return true;
                case PropType.Cart: return p.state != 2 && Cart == null;
                case PropType.Lantern: case PropType.ChapelBell: case PropType.GoatGate: return p.state == 0;
                default: return IsToy(p.type) && (LiesAbout(p) || ((p.state == 0 || p.state > ByHand) && Taken(p) < Pieces(p.type)));
            }
        }

        /// <summary>
        /// A gust, a pebble or the ground has brought it down, and there it lies. Nobody has to wait until it is put right
        /// again: a barrel that has rolled away is still a barrel.
        /// </summary>
        public bool LiesAbout(Prop p)
        {
            if (p.state <= 0 || p.state > ByHand) return false;
            long since = Time - p.placedTime;
            switch (p.type)
            {
                case PropType.ShopSign: return true;                          // it hangs by one nail, or is on the ground
                case PropType.Beehive: return since > SimTime.Minute;
                case PropType.MelonStall: return since > SimTime.Minute && since < MelonsLie;
                case PropType.Barrels:
                    if (since < 3 * SimTime.Minute) return false;
                    foreach (var r in Runners) if (r.kind == RunnerKind.Barrel && r.end >= Time) return false;
                    return true;
                default: return false;                                        // the washing is over the hills by now
            }
        }

        /// <summary>For how long the melons of a stall that has let go lie in the lane.</summary>
        public const long MelonsLie = 55 * SimTime.Minute;

        /// <summary>It has been picked up, and has not come to rest yet as far as the village knows.</summary>
        public static bool IsInHand(Prop p) => p.type == PropType.Pebble || p.type == PropType.GroundItem || p.type == PropType.Cart ? p.state == OnItsWay : p.state > ByHand;

        /// <summary>Whether something that runs into this can set it off.</summary>
        public bool CanKnock(Prop p)
        {
            if (!Mischief || p == null || !p.active || p.state != 0) return false;
            return IsToy(p.type) || p.type == PropType.Lantern || (p.type == PropType.Cart && Cart == null && Vec2.Distance(p.pos, p.originalPos) < 2f);
        }

        /// <summary>Whether this building is something to run into: it stands, or has got high enough while it is being built.</summary>
        public static bool IsWall(Building b) => Stands(b);

        // ------------------------------------------------------------------ what can be done

        PowerResult ValidateHand(PlayerInput input)
        {
            if (!Mischief) return PowerResult.Fail("In a challenge you can only nudge.");
            var at = new Vec2(input.x, input.z);
            const float Far = VillageLayout.WorldHalfSize - 5;
            if (!(Math.Abs(at.x) <= Far && Math.Abs(at.z) <= Far)) return PowerResult.Fail("That is too far from the village.");
            var step = (HandStep)(int)input.amount;
            var ok = new PowerResult { ok = true, eventId = -1 };
            if (step == HandStep.Steer) return ValidateSteer(input);
            if (step == HandStep.Lead || step == HandStep.Bring)
            {
                var c = GetCitizen(input.targetId);
                if (c == null || !IsAwakeOutside(c) || IsDown(c) || LedBy(c) < 0) return PowerResult.Fail("They are not looking.");
                if (step == HandStep.Lead) return Vec2.Distance(PositionNow(c), at) <= LeadReach ? ok : PowerResult.Fail("They can't see it from there.");
                var o = GetCitizen(input.targetId2);
                if (o == null || o.id == c.id || !IsAwakeOutside(o) || IsDown(o)) return PowerResult.Fail("Nobody is there.");
                return Vec2.Distance(PositionNow(c), PositionNow(o)) <= HitReach ? ok : PowerResult.Fail("They are too far apart.");
            }
            var p = GetProp(input.targetId);
            if (step == HandStep.Lift) return CanLift(p) ? ok : PowerResult.Fail("It takes a while to put it right again.");
            if (p == null || !p.active || !IsInHand(p)) return PowerResult.Fail("It lies still.");
            switch (step)
            {
                case HandStep.Person:
                {
                    var c = GetCitizen(input.targetId2);
                    if (c == null || !c.IsActive || !CanFall(c)) return PowerResult.Fail("They are down already.");
                    if (Vec2.Distance(PositionNow(c), at) > HitReach) return PowerResult.Fail("Nobody is there.");
                    if (BeesAreOut(p) && DirectiveOf(c)?.tag == RunTag) return PowerResult.Fail("They are running already.");
                    return ok;
                }
                case HandStep.Thing:
                {
                    var t = GetProp(input.targetId2);
                    if (t == null || t == p || !CanKnock(t)) return PowerResult.Fail("It takes a while to put it right again.");
                    return Vec2.Distance(t.pos, at) <= HitReach ? ok : PowerResult.Fail("It is not there.");
                }
                case HandStep.Rest:
                    return InRiver(at) && (p.type == PropType.Pebble || p.type == PropType.GroundItem || p.type == PropType.Cart) ? PowerResult.Fail("It would sink in the river.") : ok;
            }
            return PowerResult.Fail("Unknown push.");
        }

        static bool InRiver(Vec2 at) => VillageLayout.DistanceToRiver(at) < VillageLayout.RiverHalfWidth - 0.5f && !VillageLayout.OnBridge(at);

        // ------------------------------------------------------------------ doing it

        PowerResult DoHand(PlayerInput input)
        {
            var at = new Vec2(input.x, input.z);
            float speed = new Vec2(input.dx, input.dz).Length;
            SimEvent e;
            switch ((HandStep)(int)input.amount)
            {
                case HandStep.Lift: e = Lifted(Props[input.targetId], input.targetId2); break;
                case HandStep.Person: e = RunsInto(Props[input.targetId], Citizens[input.targetId2], at, speed); break;
                case HandStep.Thing: e = Knocks(Props[input.targetId], Props[input.targetId2], at); break;
                case HandStep.Rest: e = Lands(Props[input.targetId], at, speed); break;
                case HandStep.Lead: e = Leads(Citizens[input.targetId], InTheOpen(at)); break;
                case HandStep.Steer: Steers(Ledger.Get(input.targetId), at, new Vec2(input.dx, input.dz), input.targetId2 >= 0); e = null; break;
                default: e = Brings(Citizens[input.targetId], Citizens[input.targetId2]); break;
            }
            return new PowerResult { ok = true, eventId = e != null ? e.id : -1, message = e != null ? e.title : "" };
        }

        /// <param name="by">What got hold of it, when it wasn't the hand: a gust of wind.</param>
        SimEvent Lifted(Prop p, int by)
        {
            // barrel after barrel in quick succession is one act
            bool down = LiesAbout(p), more = IsToy(p.type) && p.state > ByHand && p.causeEventId >= 0 && Time - p.placedTime < 14 * SimTime.Minute;
            if (!more) p.causeEventId = by >= 0 && Ledger.Get(by) is SimEvent wind && wind.IsIntervention ? wind.id : -1;
            p.placedTime = Time;
            if (p.type == PropType.ChapelBell) { var pull = ActOf(p, p.pos); ToyGoes(p, pull.id); return pull; }
            PropVersion[p.id]++;
            if (!IsToy(p.type)) { p.state = p.type == PropType.Lantern ? ByHand + 1 : OnItsWay; return null; }
            // of a stack that has come down nothing is in its place any more
            p.state = down ? ByHand + Pieces(p.type) : Math.Max(p.state, ByHand) + 1;
            if (down && p.type == PropType.Barrels) Runners.RemoveAll(r => r.kind == RunnerKind.Barrel);
            Schedule(Time + HandRest(p.type), TaskKind.ToyBack, p.id);
            return p.type == PropType.GoatGate ? Ledger.Get(PushOf(p, p.pos)) : null;   // four goats don't wait for something to come of it
        }

        /// <summary>One barrel, or a few melons, are put back sooner than a whole stack that has come down.</summary>
        long HandRest(PropType t) => Math.Max((long)(40 * SimTime.Minute * Math.Min(1f, Scenario.toyRest)), ToyRest(t) / 2);

        /// <summary>The act behind whatever this thing does.</summary>
        SimEvent ActOf(Prop p, Vec2 at)
        {
            InterventionCount++;
            var (title, detail) = Deed(p.type, p.item);
            var e = Intervention(PowerType.Nudge, title, detail, at);
            _refunds[e.id] = CostOf(PowerType.Nudge);   // it cost nothing, so there is nothing to give back
            return e;
        }

        static (string title, string detail) Deed(PropType type, ItemType item) => type switch
            {
                PropType.Pebble => ("You pushed a pebble", "One finger is enough, and nobody looks up."),
                PropType.Barrels => ("You rolled a barrel", "It was going that way anyway."),
                PropType.MelonStall => ("You threw a melon", "Nobody looks up. People rarely do."),
                PropType.Laundry => ("You let the washing fly", "Two pegs, and the wind gets the blame."),
                PropType.Beehive => ("You picked up the beehive", "It hums. It hums louder."),
                PropType.ShopSign => ("You took the shop sign down", "It has been loose for years."),
                PropType.GoatGate => ("You swung the goat gate open", "The latch was never any good."),
                PropType.ChapelBell => ("You pulled the bell rope", "Nobody is standing anywhere near it."),
                PropType.Cart => ("You gave the hay cart a shove", "It has wheels for a reason."),
                PropType.Lantern => ("You took the tavern lantern off its hook", "It swings a little in the air, all by itself."),
                _ => (Moved + ItemName(item), "It lay over there. Now it doesn't."),
            };
        const string Moved = "You moved the ";

        static readonly PropType[] Holdable =
        {
            PropType.Pebble, PropType.Barrels, PropType.MelonStall, PropType.Laundry, PropType.Beehive, PropType.ShopSign, PropType.GoatGate, PropType.ChapelBell, PropType.Cart, PropType.Lantern,
        };

        /// <summary>What the player had hold of when this was done. Null: it wasn't done by hand.</summary>
        public static PropType? HeldIn(SimEvent act)
        {
            if (act == null || !act.IsIntervention || act.power != PowerType.Nudge) return null;
            foreach (var t in Holdable) if (Deed(t, default).title == act.title) return t;
            return act.title.StartsWith(Moved, StringComparison.Ordinal) ? PropType.GroundItem : (PropType?)null;
        }

        /// <summary>
        /// What everything this thing does goes back to: one act for each time it is taken up, written down when it first
        /// matters. A toy counts as a prank as well, at the place where it stands.
        /// </summary>
        int PushOf(Prop p, Vec2 at)
        {
            if (p.causeEventId >= 0) return p.causeEventId;
            int act = ActOf(p, at).id;
            var (title, detail) = p.type switch
            {
                PropType.Barrels => (Words(p.id, "A barrel on the loose!", "Rumble, rumble, barrel!", "One barrel leaves the stack"), "The other five look on."),
                PropType.MelonStall => (Words(p.id, "Flying melons!", "The melon stall loses a melon", "It is raining melons"), "They burst rather well."),
                PropType.Laundry => (Words(p.id, "The washing takes off", "A bedsheet sails away", "Clean linen on the wing"), "One peg gives, then the other."),
                PropType.Beehive => (Words(p.id, "The beehive takes a trip", "A hive falls out of the sky", "Bees. Very cross bees."), "The bees come out to discuss it."),
                PropType.ShopSign => (Words(p.id, "The shop sign comes off", "The shop sign has had enough"), "It says \"Mind Your Head\"."),
                PropType.GoatGate => (Words(p.id, "The goats are out!", "Somebody left the gate open", "Goats! Goats everywhere!"), "Four goats look at each other. Then they run."),
                _ => ("", ""),
            };
            p.causeEventId = title.Length > 0 ? Prank(p, act, title, detail).id : act;
            return p.causeEventId;
        }

        bool BeesAreOut(Prop p) => p.type == PropType.Beehive && p.state > ByHand + 1;

        /// <summary>What it does to somebody depends on what it is.</summary>
        SimEvent RunsInto(Prop p, Citizen c, Vec2 at, float speed)
        {
            int push = PushOf(p, at);
            SimEvent Down(Look look, string title, params string[] details)
            {
                var e = Tumble(c, push, look, title, Words(c.id + 1, details), 0, look == Look.Fall ? SimEventType.Trip : SimEventType.Tumble);
                CountToppled(PrankOf(e), e);
                return e;
            }
            switch (p.type)
            {
                case PropType.Pebble:
                    return speed >= BowledSpeed
                        ? Down(Look.Bowled, Words(c.id, $"{c.Name} is bowled over", $"The pebble goes straight through {c.Name}", $"{c.Name} loses to a pebble", $"Feet first, {c.Name} leaves the ground"),
                            "It was going quite fast, for a pebble.", "Both shoes come down later.", "Somebody claps. It might have been the baker.")
                        : Down(Look.Fall, Words(c.id, $"A pebble rolls under {c.Name}", $"{c.Name} steps on something round", $"{c.Name} sits down without meaning to"),
                            "It was not there a moment ago.", "They look at the pebble. The pebble looks innocent.", "The ground was closer than expected.");
                case PropType.Barrels: return Down(Look.Fly, MetBy(RunnerKind.Barrel, c), InTheAir);
                case PropType.GoatGate: return Down(Look.Butt, MetBy(RunnerKind.Goat, c), InTheAir);
                case PropType.Cart: return Down(Look.Fly, MetByCart(c), UnderHay);
                case PropType.MelonStall:
                    return Down(Look.Splat, Words(c.id, $"Splat! A melon finds {c.Name}", $"{c.Name} wears a melon", $"{c.Name} catches a melon, with their face", $"A melon and {c.Name} meet in the middle"),
                        "There are pips everywhere.", "It was a good melon, too.", "They say it is very refreshing.");
                case PropType.Laundry: return Ghost(p, push, c);
                case PropType.Beehive when BeesAreOut(p):
                {
                    var b = Record(SimEventType.Panic, BeesChase(c), Words(c.id + 1, BeeWords), 2, C(push), C(c.id), PositionNow(c), false, Look.Bees);
                    RunFrom(c, at, b.id, 9);
                    Schedule(Time + 40, TaskKind.Collide, c.id, b.id, 0);
                    return b;
                }
                case PropType.Beehive:
                    return Down(Look.Bonk, Words(c.id, $"{c.Name} catches the beehive, with their head", $"Bonk! The hive lands on {c.Name}", $"The beehive finds {c.Name}"), "It hums.", "The bees had been asleep.", "This is the good part. The bees come next.");
                case PropType.ShopSign:
                    return Down(Look.Bonk, Words(c.id, $"Bonk! The sign lands on {c.Name}", $"{c.Name} catches the sign, with their head", $"The sign finds {c.Name}"), SignWords);
                case PropType.Lantern:
                    return Down(Look.Bonk, Words(c.id, $"Clang! {c.Name} and the lantern", $"{c.Name} sees the light, briefly", $"The tavern lantern finds {c.Name}"), "It was dark anyway.", "The lantern is dented. So is the hat.", "For a moment everything is very bright.");
                default:
                {
                    var e = Down(Look.Bonk, Words(c.id, $"A {ItemName(p.item)} lands on {c.Name}'s head", $"Bonk! {c.Name} and a {ItemName(p.item)}", $"A {ItemName(p.item)} comes down on {c.Name}"), "It came out of a clear blue sky.", "They look up. There is only a crow.", "Finders, keepers.");
                    Schedule(Time + 11 * SimTime.Minute + 20, TaskKind.Keepsake, c.id, p.id);   // back on their feet, they notice what hit them
                    return e;
                }
            }
        }

        static readonly string[] InTheAir = { "Up, over, and down.", "For a moment there is a great deal of air involved.", "The landing is not graceful." };
        static readonly string[] UnderHay = { "They land in the hay that fell off it.", "They will insist they jumped.", "There is hay everywhere." };
        static readonly string[] BeeWords = { "Straight for the well, hat first.", "Arms like a windmill.", "Dignity was not taken along." };
        static readonly string[] SignWords = { "It says \"Mind Your Head\".", "Stars, briefly, and some birds.", "The sign is fine." };

        string BeesChase(Citizen c) => Words(c.id, $"Bees chase {c.Name}", $"{c.Name} runs, waving everything", $"{c.Name} has discovered bees");
        string MetByCart(Citizen c) => Words(c.id, $"The hay cart sends {c.Name} flying", $"{c.Name} goes over the top of the hay cart", $"{c.Name} meets the hay cart");

        /// <summary>It runs into another toy, the tavern lantern, or takes the chock from under the hay cart.</summary>
        SimEvent Knocks(Prop p, Prop t, Vec2 at)
        {
            int push = PushOf(p, at);
            if (t.type == PropType.Cart) return CartGoes(t, push);
            if (t.type == PropType.Lantern) return LanternFalls(t, push);
            ToyGoes(t, push);
            return Ledger.Get(t.causeEventId);
        }

        SimEvent Lands(Prop p, Vec2 at, float speed)
        {
            switch (p.type)
            {
                case PropType.Pebble:
                case PropType.GroundItem:
                    p.pos = at; p.state = p.causeEventId >= 0 ? 0 : LeftThere; p.placedTime = Time; PropVersion[p.id]++;
                    RecheckTravellers();
                    UnderTheFootOf(p, at);
                    return null;
                case PropType.Cart:
                {
                    p.pos = at; p.state = speed >= CrashSpeed ? 2 : 0; p.placedTime = Time; PropVersion[p.id]++;
                    var well = FirstBuilding(BuildingType.Well);
                    if (p.state == 2 && well != null && well.Complete && Vec2.Distance(well.pos, at) < 5f) return WellBreaks(well, PushOf(p, at));
                    return null;
                }
                case PropType.MelonStall:
                {
                    // whoever is the first to slip makes it an act; until then it is only a mess
                    int wet = 0;
                    foreach (var h in Happenings) if (h.kind == HappeningKind.Slippery && h.until > Time) wet++;
                    if (wet < 10 && !InRiver(at)) AddHappening(HappeningKind.Slippery, at, SplashReach, 35, p.causeEventId >= 0 ? p.causeEventId : OwedBy - p.id);
                    return null;
                }
                case PropType.Beehive:
                    if (BeesAreOut(p)) return null;
                    p.state = ByHand + 2; PropVersion[p.id]++;   // out they come, and after whoever they are led to
                    return Ledger.Get(PushOf(p, at));
                case PropType.Lantern:
                {
                    p.pos = at; PropVersion[p.id]++; p.state = 2;
                    double hour = SimTime.HourOfDay(Time);
                    if (!(hour >= 18 || hour < 1) || InRiver(at)) return null;
                    p.state = 1;
                    var fall = Record(SimEventType.LanternFall, "A burning lantern comes down", "Oil spills where it lands, burning.", 2, C(PushOf(p, at)), null, at);
                    Schedule(Time + 4 * SimTime.Minute, TaskKind.LanternIgnite, p.id, fall.id);
                    return fall;
                }
            }
            return null;
        }

        /// <summary>How wide a burst melon makes the ground slippery.</summary>
        public const float SplashReach = 2.2f;
        /// <summary>A happening whose cause has not been written down yet names the thing that owes it, counted down from here.</summary>
        const int OwedBy = -2;

        /// <summary>Whoever stands on the very spot where a pebble comes to rest finds it with the next step.</summary>
        void UnderTheFootOf(Prop p, Vec2 at)
        {
            if (Mischief && p.type == PropType.Pebble && StandingNear(at, 1.2f) is Citizen there)
                Schedule(Time + 50, TaskKind.Encounter, there.id, (p.id << 10) | (PropVersion[p.id] & 1023), there.activitySerial);
        }

        // ------------------------------------------------------------------ the light

        const int LedTag = -7;

        /// <summary>The glimmer somebody has their eyes on (-1: none that the player lit).</summary>
        int LedBy(Citizen c)
        {
            int id = DirectiveOf(c) is Directive d && d.tag == LedTag ? d.causeEventId : c.activity != null && c.activity.kind == ActivityKind.Distracted ? c.activity.causeEventId : -1;
            return id >= 0 && Ledger.Get(id) is SimEvent e && e.IsIntervention ? id : -1;
        }

        /// <summary>Whether somebody would come after the light right now.</summary>
        public bool CanLead(Citizen c) => Mischief && c != null && IsAwakeOutside(c) && !IsDown(c) && LedBy(c) >= 0;

        SimEvent Leads(Citizen c, Vec2 at)
        {
            int light = LedBy(c);
            SetDirective(c, ActivityKind.Distracted, OpenNode(at), at, Time + 12 * SimTime.Minute, light, LedTag, 2.1f);
            foreach (var g in Glimmers) if (g.causeEventId == light && g.citizenId == c.id) { g.pos = at; g.until = Time + 12 * SimTime.Minute; }
            return Ledger.Get(light);
        }

        SimEvent Brings(Citizen c, Citizen o)
        {
            int light = LedBy(c);
            Meet(c, o, light, "follows a light straight to", false);
            _directives.Remove(c.id);
            foreach (var g in Glimmers) if (g.causeEventId == light && g.citizenId == c.id) g.until = Time;
            Interrupt(o, ActivityKind.Socialize, 20 * SimTime.Minute, light);
            Interrupt(c, ActivityKind.Socialize, 20 * SimTime.Minute, light);
            return Ledger.Get(light);
        }
    }
}
