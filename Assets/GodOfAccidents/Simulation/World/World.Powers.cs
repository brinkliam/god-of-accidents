using System;

namespace GOA.Sim
{
    public enum InputKind { Power = 0, EnergyGrant = 1, Upgrade = 2, Hand = 3 }

    /// <summary>A single player input. A world is exactly (seed, scenario, ordered inputs).</summary>
    [Serializable]
    public class PlayerInput
    {
        public long time;
        public InputKind kind;
        public PowerType power;
        public int targetId = -1;
        public int targetId2 = -1;   // Beckon: the villager they are called over to. Hand: who or what the thing runs into
        public float x, z, dx, dz;
        public float amount;

        public PlayerInput Clone() => (PlayerInput)MemberwiseClone();

        public static PlayerInput Nudge(int propId, Vec2 to) => new PlayerInput { power = PowerType.Nudge, targetId = propId, x = to.x, z = to.z };
        public static PlayerInput GustAt(Vec2 origin, Vec2 dir) => new PlayerInput { power = PowerType.Gust, x = origin.x, z = origin.z, dx = dir.x, dz = dir.z };
        public static PlayerInput DistractCitizen(int citizenId) => new PlayerInput { power = PowerType.Distract, targetId = citizenId };
        public static PlayerInput BeckonTo(int walkerId, int toId) => new PlayerInput { power = PowerType.Beckon, targetId = walkerId, targetId2 = toId };
        public static PlayerInput DropAt(Vec2 pos) => new PlayerInput { power = PowerType.Drop, x = pos.x, z = pos.z };
        /// <summary>The crow aims for somebody's head.</summary>
        public static PlayerInput DropOn(int citizenId, Vec2 pos) => new PlayerInput { power = PowerType.Drop, targetId = citizenId, x = pos.x, z = pos.z };
        /// <param name="led">The finger stays down, and it goes where the finger goes (see HandStep.Steer).</param>
        public static PlayerInput Miracle(PowerType power, Vec2 at, bool led = false) => new PlayerInput { power = power, x = at.x, z = at.z, amount = led ? 1 : 0 };
        /// <summary>From here on this world lives by a newer edition of the rules.</summary>
        public static PlayerInput Upgrade(int rules) => new PlayerInput { kind = InputKind.Upgrade, amount = rules };
        public static PlayerInput Grant(float amount) => new PlayerInput { kind = InputKind.EnergyGrant, amount = amount };
        /// <summary>Something in the player's own hand (World.Hand.cs): which thing, what became of it, where, how fast, and with whom.</summary>
        public static PlayerInput Hand(HandStep step, int id, Vec2 at, Vec2 speed = default, int other = -1)
            => new PlayerInput { kind = InputKind.Hand, power = PowerType.Nudge, amount = (int)step, targetId = id, targetId2 = other, x = at.x, z = at.z, dx = speed.x, dz = speed.z };
    }

    public struct PowerResult
    {
        public bool ok;
        public string message;
        public int eventId;
        public static PowerResult Fail(string m) => new PowerResult { ok = false, message = m, eventId = -1 };
    }

    public sealed partial class World
    {
        public const float NudgeRange = 5f;

        public static float CostOf(PowerType p) => p switch
        {
            PowerType.Nudge => 1, PowerType.Distract => 1, PowerType.Beckon => 2, PowerType.Gust => 2, PowerType.Drop => 2, _ => IsMiracle(p) ? 0 : 3
        };

        public static bool IsUnlocked(PowerType p) => p == PowerType.Nudge || p == PowerType.Gust || p == PowerType.Distract || p == PowerType.Drop || p == PowerType.Beckon || IsMiracle(p);

        /// <summary>How far apart two villagers can be for a Beckon (a few minutes' walk).</summary>
        public const float BeckonRange = 60f;
        /// <summary>Whoever feels a Beckon doesn't stroll.</summary>
        const float BeckonHaste = 1.7f;

        public PowerResult Validate(PlayerInput input)
        {
            if (input.kind == InputKind.Hand) return ValidateHand(input);
            if (input.kind != InputKind.Power) return new PowerResult { ok = true };
            if (!IsUnlocked(input.power)) return PowerResult.Fail("That power has not awakened yet.");
            if (Scenario.maxInterventions > 0 && InterventionCount >= Scenario.maxInterventions)
                return PowerResult.Fail($"This challenge allows only {Scenario.maxInterventions} intervention{(Scenario.maxInterventions == 1 ? "" : "s")}.");
            if (Energy + 1e-4f < CostOf(input.power)) return PowerResult.Fail("Not enough divine energy.");
            switch (input.power)
            {
                case PowerType.Nudge:
                {
                    var p = GetProp(input.targetId);
                    if (p == null || !p.active || !p.nudgeable) return PowerResult.Fail("Nothing there can be nudged.");
                    if (p.type == PropType.Lantern && p.state != 0) return PowerResult.Fail("The lantern has already fallen.");
                    if (p.type == PropType.Cart && p.state != 0) return PowerResult.Fail("The cart has already rolled.");
                    if (IsToy(p.type) && p.state != 0) return PowerResult.Fail("Give them a while to put it right again.");
                    if (p.type == PropType.Pebble || p.type == PropType.GroundItem)
                    {
                        var to = new Vec2(input.x, input.z);
                        if (Vec2.Distance(to, p.pos) > NudgeRange + 0.01f) return PowerResult.Fail("A nudge can only move it a few paces.");
                        if (VillageLayout.DistanceToRiver(to) < VillageLayout.RiverHalfWidth - 0.5f) return PowerResult.Fail("It would sink in the river.");
                    }
                    return new PowerResult { ok = true };
                }
                case PowerType.Distract:
                {
                    var c = GetCitizen(input.targetId);
                    if (c == null || !c.IsActive) return PowerResult.Fail("No one is there.");
                    if (!IsAwakeOutside(c)) return PowerResult.Fail("They can't see a glimmer from where they are.");
                    if (c.activity.kind == ActivityKind.Distracted) return PowerResult.Fail("They are already lost in wonder.");
                    return new PowerResult { ok = true };
                }
                case PowerType.Beckon:
                {
                    var a = GetCitizen(input.targetId); var b = GetCitizen(input.targetId2);
                    if (a == null || !a.IsActive) return PowerResult.Fail("Choose who to call over.");
                    if (b == null || !b.IsActive) return PowerResult.Fail("Choose who they should go to.");
                    if (a.id == b.id) return PowerResult.Fail("Pick two different people.");
                    if (!IsAwakeOutside(a) || !IsAwakeOutside(b)) return PowerResult.Fail("Both need to be awake and outdoors.");
                    if (a.offMapResident || b.offMapResident) return PowerResult.Fail("Travelling folk won't linger.");
                    if (Vec2.Distance(PositionNow(a), PositionNow(b)) > BeckonRange) return PowerResult.Fail("They are too far apart. Pick someone closer.");
                    return new PowerResult { ok = true };
                }
                case PowerType.Gust:
                {
                    var d = new Vec2(input.dx, input.dz);
                    if (d.Length < 0.1f) return PowerResult.Fail("Choose a direction for the wind.");
                    return new PowerResult { ok = true };
                }
                case PowerType.Drop:
                {
                    var to = new Vec2(input.x, input.z);
                    if (Math.Abs(to.x) > VillageLayout.WorldHalfSize - 5 || Math.Abs(to.z) > VillageLayout.WorldHalfSize - 5) return PowerResult.Fail("The crow won't fly so far.");
                    if (Vec2.Distance(to, VillageLayout.OakPos) > 140) return PowerResult.Fail("Too far from the crow's oak.");
                    foreach (var b in Birds) if (!b.landed) return PowerResult.Fail("The crow is already on the wing.");
                    return new PowerResult { ok = true };
                }
            }
            if (IsMiracle(input.power))
            {
                if (!Mischief) return PowerResult.Fail("Miracles don't work in a challenge.");
                if (Math.Abs(input.x) > VillageLayout.WorldHalfSize || Math.Abs(input.z) > VillageLayout.WorldHalfSize) return PowerResult.Fail("That is too far from the village.");
                return new PowerResult { ok = true };
            }
            return PowerResult.Fail("Unknown power.");
        }

        /// <summary>Apply a player input at the current simulation time.</summary>
        public PowerResult Apply(PlayerInput input)
        {
            var v = Validate(input);
            if (!v.ok) return v;
            if (input.kind == InputKind.EnergyGrant)
            {
                Energy = Math.Min(Scenario.maxEnergy, Energy + input.amount); // a reward never overfills the well
                if (Scenario.isRush) ToysReady();
                return new PowerResult { ok = true, eventId = -1, message = $"+{input.amount:0} divine energy" };
            }
            if (input.kind == InputKind.Upgrade) { UpgradeTo((int)input.amount); return new PowerResult { ok = true, eventId = -1, message = "" }; }
            if (input.kind == InputKind.Hand) return DoHand(input);
            Energy -= CostOf(input.power);
            InterventionCount++;
            SimEvent e;
            switch (input.power)
            {
                case PowerType.Nudge: e = DoNudge(input); break;
                case PowerType.Gust: e = DoGust(input); break;
                case PowerType.Distract: e = DoDistract(input); break;
                case PowerType.Beckon: e = DoBeckon(input); break;
                case PowerType.Drop: e = DoDrop(input); break;
                default: e = DoMiracle(input); break;
            }
            return new PowerResult { ok = true, eventId = e.id, message = e.title };
        }

        SimEvent Intervention(PowerType p, string title, string detail, Vec2 pos)
        {
            var e = Record(SimEventType.Intervention, title, detail, 1, null, null, pos);
            e.power = p;
            return e;
        }

        SimEvent DoNudge(PlayerInput input)
        {
            var p = Props[input.targetId];
            if (IsToy(p.type)) return NudgeToy(p);
            if (p.type == PropType.Lantern)
            {
                double h = SimTime.HourOfDay(Time);
                bool lit = h >= 18 || h < 1;
                var e = Intervention(PowerType.Nudge, "You nudged the tavern lantern", lit ? "The lit lantern swings, slips its hook, and falls." : "The cold lantern drops from its hook.", p.pos);
                LanternFalls(p, e.id);
                return e;
            }
            if (p.type == PropType.Cart)
            {
                var e = Intervention(PowerType.Nudge, "You nudged the wheel chock", "The chock slides out from under the hay cart's wheel.", p.pos);
                CartGoes(p, e.id);
                return e;
            }
            var to = new Vec2(input.x, input.z);
            string what = p.type == PropType.Pebble ? "a pebble" : $"the {ItemName(p.item)}";
            var ev = Intervention(PowerType.Nudge, $"You nudged {what}", $"{Capital(what)} rolls {Vec2.Distance(p.pos, to):0.0} paces {Compass(to - p.pos)}.", to);
            p.pos = to;
            p.causeEventId = ev.id;
            p.state = 0;
            PropVersion[p.id]++;
            RecheckTravellers();
            UnderTheFootOf(p, to);
            return ev;
        }

        SimEvent LanternFalls(Prop p, int cause)
        {
            double h = SimTime.HourOfDay(Time);
            bool lit = h >= 18 || h < 1;
            p.state = 1;
            PropVersion[p.id]++;
            var fall = Record(SimEventType.LanternFall, lit ? "A burning lantern falls" : "A lantern clatters to the porch",
                lit ? "Oil spills across the boards of the Crooked Kettle's porch, burning." : "It dents. Nobody minds much.", lit ? 2 : 0, C(cause), null, p.pos);
            if (lit) Schedule(Time + 4 * SimTime.Minute, TaskKind.LanternIgnite, p.id, fall.id);
            else p.state = 2;
            return fall;
        }

        /// <summary>The chock is out: down the chapel lane it goes.</summary>
        SimEvent CartGoes(Prop p, int cause)
        {
            p.state = 1;
            PropVersion[p.id]++;
            var roll = Record(SimEventType.CartRoll, "The hay cart rolls loose!", "It gathers speed down the chapel lane toward the green.", 2, C(cause), null, p.pos);
            Cart = new CartRoll { from = p.pos, to = VillageLayout.CartEnd, start = Time, end = Time + (Mischief ? 11 : 3) * SimTime.Minute, causeEventId = roll.id }; // slow enough to watch
            _cartHits.Clear();
            Schedule(Time + 15, TaskKind.CartStep);
            return roll;
        }

        SimEvent DoGust(PlayerInput input)
        {
            var origin = new Vec2(input.x, input.z);
            var dir = new Vec2(input.dx, input.dz).Normalized;
            var e = Intervention(PowerType.Gust, $"You stirred a gust toward the {Compass(dir)}", "The air over the vale shivers and leans.", origin);
            Gust = new WindGust { origin = origin, dir = dir, strength = 1f, start = Time, end = Time + 90 * SimTime.Minute, causeEventId = e.id };

            // light things on the ground are carried downwind
            // (in a free village they roll before the player's eyes, and come to rest by hand: see World.Hand.cs)
            bool moved = false, seen = Mischief && input.amount > 0;
            foreach (var p in Props)
            {
                if (seen || !p.active || p.type != PropType.GroundItem || p.state == OnItsWay) continue;
                if (Vec2.Distance(p.pos, origin) > 25f) continue;
                var to = p.pos + dir * 4f;
                if (VillageLayout.DistanceToRiver(to) < VillageLayout.RiverHalfWidth) continue;
                var mv = Record(SimEventType.ItemDropped, $"The wind carries the {ItemName(p.item)}", $"It skitters four paces {Compass(dir)}.", 1, C(e.id, p.causeEventId), null, to);
                p.pos = to; p.causeEventId = mv.id; PropVersion[p.id]++; moved = true;
            }
            if (moved) RecheckTravellers();

            BlowEmbers(dir, 1f, e.id, origin, 0.3);
            if (Mischief) GustPranks(origin, dir, e.id);
            Schedule(Time + 10 * SimTime.Minute, TaskKind.GustTick);
            return e;
        }

        SimEvent DoDistract(PlayerInput input)
        {
            var c = Citizens[input.targetId];
            var pos = PositionNow(c);
            var e = Intervention(PowerType.Distract, $"You set a glimmer before {c.Name}'s eyes", $"{c.Name} stops dead, enchanted by a drifting mote of light.", pos);
            Interrupt(c, ActivityKind.Distracted, 25 * SimTime.Minute, e.id);
            Remember(c, "Saw a strange glimmer in the air", e.id);
            Glimmers.Add(new Glimmer { pos = pos, until = Time + 25 * SimTime.Minute, citizenId = c.id, causeEventId = e.id });

            // anyone idling nearby notices it too
            foreach (var o in Citizens)
            {
                if (o.id == c.id || !IsAwakeOutside(o) || o.activity.kind == ActivityKind.Travel || o.activity.kind == ActivityKind.FightFire) continue;
                if (Vec2.Distance(PositionNow(o), pos) > (o.Has(Trait.Curious) ? 14f : 10f)) continue; // curious eyes notice from farther
                double join = o.Has(Trait.Curious) ? 1.0 : 0.5;
                if (!Rand.Chance(join, Seed, o.id, Time, c.id, (int)Salt.Meet)) continue;
                Interrupt(o, ActivityKind.Distracted, 20 * SimTime.Minute, e.id);
                Meet(o, c, e.id, "wanders over to stand beside", true);
            }
            RecheckTravellers();
            return e;
        }

        /// <summary>A feeling of "I should go and say hello": the first villager walks over to the second and they meet.</summary>
        SimEvent DoBeckon(PlayerInput input)
        {
            var a = Citizens[input.targetId]; var b = Citizens[input.targetId2];
            var at = PositionNow(b);
            var e = Intervention(PowerType.Beckon, $"You beckoned {a.Name} toward {b.Name}", $"{a.Name} suddenly feels they ought to go and say hello to {b.Name}.", at);
            Remember(a, $"Felt a pull to go and see {b.Name}", e.id);
            // long enough for the walk (lanes and detours make it longer than the straight line) and a talk
            float walk = Vec2.Distance(PositionNow(a), at) * 1.8f + 6f;
            // (rules 1 took everybody for a sprinter: whoever was waiting had often left again just before the other came)
            long wait = (long)(walk / (Rules >= 2 ? WalkSpeed(a) : Math.Max(0.05f, SpeedOf(a)))) + 30 * SimTime.Minute;
            long until = Time + wait;
            // the one they are going to waits where they are; the walker comes to stand beside them
            Interrupt(b, ActivityKind.Socialize, wait, e.id);
            var side = at + (PositionNow(a) - at).Normalized * 1.2f;
            SetDirective(a, ActivityKind.Socialize, Nav.Nearest(at, n => !VillageLayout.IndoorNodes.Contains(n.name)), side, until, e.id, -2, Rules >= 2 ? BeckonHaste : 1f);
            Schedule(Time + 30, TaskKind.BeckonCheck, a.id, b.id, e.id);
            RecheckTravellers();
            return e;
        }

        void BeckonCheck(int aId, int bId, int cause)
        {
            var a = GetCitizen(aId); var b = GetCitizen(bId);
            var d = a != null ? DirectiveOf(a) : null;
            if (a == null || b == null || !a.IsActive || !b.IsActive || d == null || d.tag != -2 || d.causeEventId != cause) return;
            if (Vec2.Distance(PositionNow(a), PositionNow(b)) <= 2.5f)
            {
                Meet(a, b, cause, "walks over and strikes up a conversation with", false);
                // they talk for a while before going back to their day
                _directives[a.id] = new Directive { kind = ActivityKind.Socialize, nodeId = d.nodeId, pos = d.pos, until = Math.Min(d.until, Time + 20 * SimTime.Minute), causeEventId = cause, tag = -3 };
                return;
            }
            // the one they were going to has wandered off: follow while they are still outside and near
            var pb = PositionNow(b);
            if (Vec2.Distance(pb, d.pos) > 3f && IsAwakeOutside(b) && Vec2.Distance(PositionNow(a), pb) <= BeckonRange)
            {
                var side = pb + (PositionNow(a) - pb).Normalized * 1.2f;
                SetDirective(a, ActivityKind.Socialize, Nav.Nearest(pb, n => !VillageLayout.IndoorNodes.Contains(n.name)), side, d.until, cause, -2, d.haste);
            }
            Schedule(Time + 30, TaskKind.BeckonCheck, aId, bId, cause);
        }

        /// <summary>How long what the crow drops from right overhead takes to come down.</summary>
        public const long Overhead = 48;

        /// <summary>What the crow would bring if it were called now.</summary>
        public ItemType CrowHas => NestProp() is Prop nest && nest.hoard != null && nest.hoard.Count > 0 ? nest.hoard[0] : ItemType.Feather;

        SimEvent DoDrop(PlayerInput input)
        {
            var to = new Vec2(input.x, input.z);
            var nest = NestProp();
            ItemType item = ItemType.Feather;
            if (nest != null && nest.hoard != null && nest.hoard.Count > 0) { item = nest.hoard[0]; nest.hoard.RemoveAt(0); }
            var e = Intervention(PowerType.Drop, "You sent the crow aloft", $"The crow leaves the old oak with something glinting in its beak.", to);
            // the player may have flown it there already: then it only has to let go
            bool overhead = Mischief && input.amount > 0;
            long flight = overhead ? Overhead : 4 * SimTime.Minute;
            Birds.Add(new BirdFlight { from = overhead ? to : VillageLayout.OakPos, to = to, start = Time, end = Time + flight, item = item, causeEventId = e.id, targetId = input.targetId });
            Schedule(Time + flight, TaskKind.BirdArrive, Birds.Count - 1);
            return e;
        }

        public static string Compass(Vec2 d)
        {
            double a = Math.Atan2(d.z, d.x) * 180 / Math.PI; // 0 = east, 90 = north
            string[] names = { "east", "north-east", "north", "north-west", "west", "south-west", "south", "south-east" };
            int idx = (int)Math.Round(((a % 360) + 360) % 360 / 45.0) % 8;
            return names[idx];
        }

        static string Capital(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);
    }
}
