using System;
using System.Collections.Generic;

namespace GOA.Sim
{
    public enum TownKind { None, Fair, Flood, Plague, RoyalVisit }

    /// <summary>
    /// The living village (sandbox and bonus worlds). Every 20-40 seconds of real play something happens on its own:
    /// one of 34 event templates, each with several wordings, chosen so nothing repeats back to back and no template
    /// fires more than twice a day. Grudges give villagers motives (a theft leads to an accusation, a rivalry to
    /// sabotage, sabotage to a family feud), settlers arrive and new cottages go up, and once a day the whole vale
    /// has a town day (fair, flood, plague scare, royal visit). None of it is ever credited to the player.
    /// </summary>
    public sealed partial class World
    {
        // ------------------------------------------------------------------ public state the view reads

        public TownKind TownToday = TownKind.None;
        public long TownDay = -1;
        public int TownEventId = -1;
        public bool IsTownDay(TownKind k) => TownToday == k && TownDay == SimTime.DayIndex(Time);

        // ------------------------------------------------------------------ variety bookkeeping

        readonly Dictionary<int, int> _lifeUsedToday = new Dictionary<int, int>();
        long _lifeDay = -1;
        int _lastLifeTemplate = -1;
        string _lastLifeLine = "";
        TownKind _lastTown = TownKind.None;
        int _arrivalsToday;
        int _settlerFamilies;

        const int LifeTemplates = 34;
        const int SettlerSlot = 200;
        enum LifeFollowKind { ChildFound = 1, Accusation = 2, Feud = 3, Recovery = 4 }

        // ------------------------------------------------------------------ scheduling

        void ScheduleLifeDay(long now, bool firstDay)
        {
            long day = SimTime.DayIndex(now);
            long dayStart = day * SimTime.Day;
            int n = Math.Max(1, Scenario.lifePerDay);
            int nNight = Math.Max(2, n / 5);
            int nDay = n - nNight;
            for (int i = 0; i < nDay; i++)
            {
                // waking hours, stratified so there is never a long quiet stretch
                double h = 6.6 + 15.0 * (i + 0.25 + 0.5 * Rand.U01(Seed, day, i, 0, (int)Salt.Life)) / nDay; // gentle jitter: never a long silence
                long t = SimTime.At(dayStart, h);
                if (t > Time) Schedule(t, TaskKind.Life, i);
            }
            for (int i = 0; i < nNight; i++)
            {
                // the small hours: before dawn and late evening
                double h = i % 2 == 0 ? 0.5 + 5.0 * Rand.U01(Seed, day, i, 1, (int)Salt.Life) : 21.8 + 2.0 * Rand.U01(Seed, day, i, 2, (int)Salt.Life);
                long t = SimTime.At(dayStart, h);
                if (t > Time) Schedule(t, TaskKind.Life, 100 + i);
            }
            // the first three days each bring a settler family: by day four the vale has new faces and new cottages
            if (day < 3) Schedule(SimTime.At(dayStart, day == 0 ? 14.5 : 11.2), TaskKind.Life, SettlerSlot);
            // one town-wide event a day; on the first day it comes early enough to be part of the first minutes
            long town = SimTime.At(dayStart, firstDay ? 12.5 : 10.5 + 2.5 * Rand.U01(Seed, day, 0, 3, (int)Salt.Town));
            if (town > Time) Schedule(town, TaskKind.TownEvent, (int)(day % 100000));
        }

        void EnergyTick()
        {
            Schedule(Time + 6 * SimTime.Minute, TaskKind.EnergyTick);
            float rate = SimTime.DayIndex(Time) < 3 ? Scenario.energyPerHourEarly : Scenario.energyPerHourLate;
            Energy = Math.Min(Scenario.maxEnergy, Energy + rate * 0.1f);
        }

        // ------------------------------------------------------------------ helpers

        bool IsNight() { double h = SimTime.HourOfDay(Time); return h >= 21.5 || h < 6; }

        string Words(int slot, params string[] variants)
        {
            long day = SimTime.DayIndex(Time);
            int k = Rand.Range(0, variants.Length, Seed, day, slot, Ledger.Count, (int)Salt.LifeWords);
            for (int i = 0; i < variants.Length; i++)
            {
                var v = variants[(k + i) % variants.Length];
                if (v != _lastLifeLine) return v;
            }
            return variants[k];
        }

        SimEvent LifeRecord(SimEventType type, string title, string detail, int magnitude, int[] causes, int[] actors, Vec2? pos, Look look = Look.None)
        {
            _lastLifeLine = title;
            return Record(type, title, detail, magnitude, causes, actors, pos, false, look);
        }

        List<Citizen> Adults(bool outsideOnly)
        {
            var list = new List<Citizen>();
            foreach (var c in Citizens)
                if (c.IsActive && !c.offMapResident && IsGrownUp(c) && (!outsideOnly || (IsAwakeOutside(c) && c.activity.kind != ActivityKind.FightFire))) list.Add(c);
            return list;
        }

        List<Citizen> Kids(bool outsideOnly)
        {
            var list = new List<Citizen>();
            foreach (var c in Citizens)
            {
                int a = c.AgeYears(Time);
                if (c.IsActive && a >= 5 && a < 14 && (!outsideOnly || IsAwakeOutside(c))) list.Add(c);
            }
            return list;
        }

        T Pick<T>(List<T> list, long day, int slot, int salt) where T : class =>
            list.Count == 0 ? null : list[Rand.Range(0, list.Count, Seed, day, slot, salt, (int)Salt.LifePick)];

        Vec2 NodePos(string name) => Nav[name] >= 0 ? Nav.Node(Nav[name]).pos : new Vec2(0, 0);

        void MakeRivals(Citizen a, Citizen b, int cause)
        {
            var r1 = EnsureRelation(a, b); r1.kind = RelationKind.Rival; r1.causeEventId = cause;
            var r2 = EnsureRelation(b, a); r2.kind = RelationKind.Rival; r2.causeEventId = cause;
        }

        void Replan(Citizen c)
        {
            if (!c.IsActive || c.offMapResident || c.activity == null || c.activity.kind == ActivityKind.Sleep || c.activity.kind == ActivityKind.FightFire) return;
            c.activitySerial++;
            Decide(c);
        }

        // ------------------------------------------------------------------ the picker

        void LifeEvent(int slot)
        {
            long day = SimTime.DayIndex(Time);
            if (day != _lifeDay) { _lifeDay = day; _lifeUsedToday.Clear(); _arrivalsToday = 0; }
            if (slot == SettlerSlot) { if (SettlerFamily(day, slot)) { _lifeUsedToday.TryGetValue(24, out int u); _lifeUsedToday[24] = u + 1; } return; }
            bool night = IsNight();
            int start = Rand.Range(0, LifeTemplates, Seed, day, slot, 0, (int)Salt.LifePick);
            for (int k = 0; k < LifeTemplates; k++)
            {
                int id = (start + k * 7) % LifeTemplates; // stride 7 is coprime with 34: visits every template once
                if (id == _lastLifeTemplate) continue;
                _lifeUsedToday.TryGetValue(id, out int used);
                if (used >= 2) continue;
                if (IsNightTemplate(id) != night) continue;
                if (!TryLife(id, day, slot)) continue;
                _lifeUsedToday[id] = used + 1;
                _lastLifeTemplate = id;
                return;
            }
        }

        static bool IsNightTemplate(int id) => id >= 29;

        bool TryLife(int id, long day, int slot)
        {
            var outside = Adults(true);
            switch (id)
            {
                case 0: { var a = Pick(outside, day, slot, 1); if (a == null) return false; DropBasket(a, false); return true; }
                case 1: { var a = Pick(outside, day, slot, 2); if (a == null) return false; StrayAnimal(a, outside, day, slot); return true; }
                case 2: { var a = Pick(outside, day, slot, 3); if (a == null) return false; SpillBarrow(a, day, slot); return true; }
                case 3: { var a = Pick(outside, day, slot, 4); if (a == null || Nearest(a, outside, 18f) == null) return false; Argument(a, outside, day, slot); return true; }
                case 4: { var a = Pick(outside, day, slot, 5); if (a == null) return false; LuckyFind(a); return true; }
                case 5: return MarketFight(outside, day, slot);
                case 6: return LoversQuarrel(day, slot);
                case 7: return Proposal(day, slot);
                case 8: return Gift(outside, day, slot);
                case 9: return ChildrensGame(day, slot);
                case 10: return Wager(outside, day, slot);
                case 11: return Rumour(day, slot);
                case 12: return Pickpocket(outside, day, slot);
                case 13: return Sabotage(day, slot);
                case 14: return Reconcile(day, slot);
                case 15: return BarnRaising(outside, day, slot);
                case 16: return LostChild(outside, day, slot);
                case 17: return BeeSwarm(outside, day, slot);
                case 18: return FoxRaid(day, slot, false);
                case 19: return OldTale(outside, day, slot);
                case 20: return Fever(day, slot);
                case 21: return SuddenShower(day, slot);
                case 22: return BakeryMishap(outside, day, slot);
                case 23: return Traveller(day, slot);
                case 24: return SettlerFamily(day, slot);
                case 25: return Wedding(day, slot);
                case 26: return TavernSong(outside, day, slot);
                case 27: { if (day < 3) return false; HearthSpark(day, slot); return true; }
                case 28: return FamilyFeud(day, slot, -1);
                case 29: return NightThief(day, slot);
                case 30: return MoonlitTryst(day, slot);
                case 31: return RestlessNight(day, slot);
                case 32: return FoxRaid(day, slot, true);
                case 33: return NightThunder(day, slot);
            }
            return false;
        }

        // ------------------------------------------------------------------ day templates

        bool MarketFight(List<Citizen> outside, long day, int slot)
        {
            var market = NodePos("Market");
            var near = outside.FindAll(c => Vec2.Distance(PositionNow(c), market) < 22f);
            var a = Pick(near, day, slot, 10);
            if (a == null) return false;
            var b = Nearest(a, near, 20f);
            if (b == null) return false;
            string what = Words(slot, "a short-weighted sack of flour", "the last good cabbage", "a spot for a stall", "who owes whom for a goose");
            var e = LifeRecord(SimEventType.Brawl, Words(slot + 1, $"{a.Name} and {b.Name} come to blows at the market", $"A shoving match at the market: {a.Name} against {b.Name}", $"Fists fly between {a.Name} and {b.Name} by the stalls"),
                $"It started over {what}. A crowd gathers to watch.", 2, null, C(a.id, b.id), market, Look.Quarrel);
            AdjustAffinity(a, b, -40, e.id);
            Interrupt(a, ActivityKind.Idle, 20 * SimTime.Minute, e.id); Interrupt(b, ActivityKind.Idle, 20 * SimTime.Minute, e.id);
            var r = a.Rel(b.id);
            if (r != null && r.affinity <= -30 && r.kind != RelationKind.Spouse && !AreFamily(a, b))
            {
                var rv = LifeRecord(SimEventType.Rivalry, $"{a.Name} and {b.Name} become rivals", Words(slot + 2, "Neither will forget this.", "Bruised pride outlasts bruises.", "From now on they cross the street to avoid each other."), 2, C(e.id), C(a.id, b.id), market);
                MakeRivals(a, b, rv.id);
            }
            if (Rand.Chance(0.3, Seed, day, slot, 11, (int)Salt.Life)) { b.injuredUntilDay = (int)day + 1; }
            return true;
        }

        bool LoversQuarrel(long day, int slot)
        {
            foreach (var a in Citizens)
            {
                if (!a.IsActive || !IsAwakeOutside(a)) continue;
                foreach (var kv in a.relations)
                {
                    if (kv.Value.kind != RelationKind.Courting) continue;
                    var b = GetCitizen(kv.Key);
                    if (b == null || !b.IsActive) continue;
                    if (!Rand.Chance(0.5, Seed, day, slot, a.id, (int)Salt.Life)) continue;
                    var e = LifeRecord(SimEventType.Mishap, Words(slot, $"{a.Name} and {b.Name} quarrel", $"A lovers' tiff: {a.Name} and {b.Name}", $"{a.Name} storms away from {b.Name}"),
                        Words(slot + 1, "Something about a dance promised to someone else.", "The whole lane hears it.", "It ends with a slammed door."), 2, C(kv.Value.causeEventId), C(a.id, b.id), PositionNow(a));
                    AdjustAffinity(a, b, -18, e.id);
                    Interrupt(a, ActivityKind.Idle, 15 * SimTime.Minute, e.id);
                    return true;
                }
            }
            return false;
        }

        bool Proposal(long day, int slot)
        {
            foreach (var a in Citizens)
            {
                if (!a.IsActive || !IsAwakeOutside(a)) continue;
                foreach (var kv in a.relations)
                {
                    if (kv.Value.kind != RelationKind.Courting || kv.Value.affinity < 55) continue;
                    var b = GetCitizen(kv.Key);
                    if (b == null || !b.IsActive || a.spouseId >= 0 || b.spouseId >= 0) continue;
                    var e = LifeRecord(SimEventType.Courtship, Words(slot, $"{a.Name} proposes to {b.Name}", $"{a.Name} asks {b.Name} to marry", $"On one knee by the well: {a.Name} and {b.Name}"),
                        Words(slot + 1, "There are happy tears. The answer is yes.", "Half the village pretends not to be watching.", "A ring of plaited straw, for now."), 2, C(kv.Value.causeEventId), C(a.id, b.id), PositionNow(a));
                    AdjustAffinity(a, b, 30, e.id); // a wedding soon follows
                    kv.Value.causeEventId = e.id;
                    var back = b.Rel(a.id); if (back != null) back.causeEventId = e.id;
                    return true;
                }
            }
            return false;
        }

        bool Wedding(long day, int slot)
        {
            foreach (var a in Citizens)
            {
                if (!a.IsActive || a.offMapResident) continue;
                foreach (var kv in a.relations)
                {
                    if (kv.Value.kind != RelationKind.Courting || kv.Value.affinity < 70) continue;
                    var b = GetCitizen(kv.Key);
                    if (b == null || !b.IsActive || a.spouseId >= 0 || b.spouseId >= 0) continue;
                    var chapel = NodePos("Chapel");
                    var e = LifeRecord(SimEventType.Marriage, Words(slot, $"{a.Name} marries {b.Name}", $"Wedding bells for {a.Name} and {b.Name}", $"{a.Name} and {b.Name} wed at the chapel"),
                        Words(slot + 1, "The whole vale turns out in its best.", "There is dancing on the green until dark.", "Someone cries all through the vows."), 2, C(kv.Value.causeEventId), C(a.id, b.id), chapel);
                    Marry(a, b, e.id);
                    Remember(a, $"Married {b.Name}", e.id); Remember(b, $"Married {a.Name}", e.id);
                    SettleCouple(a, b, e.id);
                    return true;
                }
            }
            return false;
        }

        bool Gift(List<Citizen> outside, long day, int slot)
        {
            var a = Pick(outside, day, slot, 20);
            if (a == null) return false;
            var b = Nearest(a, outside, 25f);
            if (b == null) return false;
            string thing = Words(slot, "a jar of honey", "a mended shawl", "a carved spoon", "a basket of eggs", "a sprig of lavender");
            var e = LifeRecord(SimEventType.Meeting, Words(slot + 1, $"{a.Name} gives {b.Name} {thing}", $"A gift from {a.Name} to {b.Name}", $"{a.Name} surprises {b.Name} with {thing}"),
                "A small kindness. It is remembered.", 2, null, C(a.id, b.id), PositionNow(a));
            AdjustAffinity(a, b, 18, e.id);
            return true;
        }

        bool ChildrensGame(long day, int slot)
        {
            var kids = Kids(true);
            var a = Pick(kids, day, slot, 21);
            if (a == null) return false;
            var b = Nearest(a, kids, 30f);
            if (b == null) return false;
            string game = Words(slot, "a hoop race", "hide and seek", "knucklebones", "a game of tag round the well");
            var e = LifeRecord(SimEventType.Meeting, Words(slot + 1, $"{a.Name} and {b.Name} play {game}", $"Laughter on the green: {a.firstName} and {b.firstName}", $"{a.Name} challenges {b.Name} to {game}"),
                "Somebody cheats. Nobody minds.", 2, null, C(a.id, b.id), PositionNow(a));
            AdjustAffinity(a, b, 14, e.id);
            return true;
        }

        bool Wager(List<Citizen> outside, long day, int slot)
        {
            var a = Pick(outside, day, slot, 22);
            if (a == null) return false;
            var b = Nearest(a, outside, 25f);
            if (b == null) return false;
            bool aWins = Rand.Chance(0.5, Seed, day, slot, 23, (int)Salt.Life);
            var w = aWins ? a : b; var l = aWins ? b : a;
            var e = LifeRecord(SimEventType.Gamble, Words(slot, $"{a.Name} and {b.Name} lay a wager", $"A bet between {a.Name} and {b.Name}", $"{a.Name} bets {b.Name} a silver piece"),
                $"{Words(slot + 1, "On whether it will rain by noon.", "On who can lift the mill stone.", "On the colour of the next calf.")} {w.firstName} wins.", 2, null, C(a.id, b.id), PositionNow(a));
            w.wealth += 4; l.wealth = Math.Max(0, l.wealth - 4);
            if (l.Has(Trait.Greedy) || l.Has(Trait.Reckless)) AdjustAffinity(w, l, -20, e.id);
            return true;
        }

        bool Rumour(long day, int slot)
        {
            // gossip has a target: a rival if there is one, otherwise whoever stands out
            Citizen teller = null, target = null; int cause = -1;
            foreach (var c in Citizens)
            {
                if (!c.IsActive || !IsAwakeOutside(c) || c.AgeYears(Time) < 16) continue;
                foreach (var kv in c.relations)
                    if (kv.Value.kind == RelationKind.Rival) { var t = GetCitizen(kv.Key); if (t != null && t.IsActive) { teller = c; target = t; cause = kv.Value.causeEventId; break; } }
                if (teller != null) break;
            }
            if (teller == null)
            {
                var outside = Adults(true);
                teller = Pick(outside.FindAll(c => c.Has(Trait.Greedy) || c.Has(Trait.Charismatic)), day, slot, 24);
                if (teller == null) return false;
                var others = Adults(false); others.Remove(teller);
                target = Pick(others, day, slot, 25);
                if (target == null) return false;
            }
            var listener = Nearest(teller, Adults(true), 25f, o => o.id != target.id);
            var e = LifeRecord(SimEventType.Rivalry, Words(slot, $"{teller.Name} spreads a rumour about {target.Name}", $"Whispers about {target.Name}", $"{teller.Name} gossips about {target.Name}"),
                Words(slot + 1, "Something about a missing goose.", "That they water the ale.", "That they were seen at the crossroads after dark."), 2, cause >= 0 ? C(cause) : null, C(teller.id, target.id), PositionNow(teller));
            target.fame = Math.Max(0, target.fame - 1);
            AdjustAffinity(teller, target, -12, e.id);
            if (listener != null) AdjustAffinity(listener, target, -10, e.id);
            return true;
        }

        bool Pickpocket(List<Citizen> outside, long day, int slot)
        {
            var thief = Pick(outside.FindAll(c => c.Has(Trait.Greedy) || c.Has(Trait.Reckless)), day, slot, 26);
            if (thief == null) return false;
            var victim = Nearest(thief, outside, 25f, o => o.wealth >= 6);
            if (victim == null) return false;
            int amount = Math.Min(victim.wealth, 6);
            victim.wealth -= amount; thief.wealth += amount;
            bool caught = Rand.Chance(0.55, Seed, day, slot, 27, (int)Salt.Life);
            var e = LifeRecord(SimEventType.Theft, Words(slot, $"{victim.Name}'s purse goes missing", $"A thief at large: {victim.Name} is robbed", $"{victim.Name} finds their pocket cut"),
                caught ? $"{victim.firstName} saw who it was." : "Nobody saw a thing. Everyone has a theory.", 2, null, C(victim.id, thief.id), PositionNow(victim));
            Remember(victim, "Was robbed", e.id);
            if (caught) Schedule(Time + 40 * SimTime.Minute, TaskKind.LifeFollow, (int)LifeFollowKind.Accusation, (victim.id << 16) | thief.id, e.id);
            return true;
        }

        bool Sabotage(long day, int slot)
        {
            // a grudge becomes a deed: someone with a rival spoils their work
            foreach (var a in Citizens)
            {
                if (!a.IsActive || a.offMapResident || a.AgeYears(Time) < 16 || !IsAwakeOutside(a)) continue;
                foreach (var kv in a.relations)
                {
                    if (kv.Value.kind != RelationKind.Rival) continue;
                    var b = GetCitizen(kv.Key);
                    if (b == null || !b.IsActive || b.offMapResident) continue;
                    if (a.Has(Trait.Kind) && !a.Has(Trait.Greedy)) continue; // kind people don't
                    string deed = b.occupation switch
                    {
                        Occupation.Farmer => "tramples a row of " + b.firstName + "'s seedlings",
                        Occupation.Smith => "hides " + b.firstName + "'s best hammer in the river",
                        Occupation.Shopkeeper => "loosens the legs of " + b.firstName + "'s stall",
                        Occupation.Innkeeper => "waters " + b.firstName + "'s ale",
                        Occupation.Fisher => "cuts a hole in " + b.firstName + "'s net",
                        _ => "lets the air out of " + b.firstName + "'s plans (and the goat out of the pen)",
                    };
                    var e = LifeRecord(SimEventType.Sabotage, Words(slot, $"{a.Name} sabotages {b.Name}", $"Mischief: {a.Name} strikes at {b.Name}", $"{a.Name} gets even with {b.Name}"),
                        $"{a.firstName} {deed}.", 2, C(kv.Value.causeEventId), C(a.id, b.id), PositionNow(a));
                    if (b.occupation == Occupation.Farmer) { Food = Math.Max(0, Food - 2); LastFoodLossEventId = e.id; }
                    b.mood = Math.Max(0, b.mood - 0.15f);
                    AdjustAffinity(a, b, -15, e.id);
                    // the families will not let it lie
                    Schedule(Time + 16 * SimTime.Hour, TaskKind.LifeFollow, (int)LifeFollowKind.Feud, (a.id << 16) | b.id, e.id);
                    return true;
                }
            }
            return false;
        }

        bool FamilyFeud(long day, int slot, int causeOverride)
        {
            foreach (var a in Citizens)
            {
                if (!a.IsActive || a.offMapResident) continue;
                foreach (var kv in a.relations)
                {
                    if (kv.Value.kind != RelationKind.Rival) continue;
                    var b = GetCitizen(kv.Key);
                    if (b == null || !b.IsActive || a.familyName == b.familyName) continue;
                    if (!StartFeud(a, b, causeOverride >= 0 ? causeOverride : kv.Value.causeEventId, slot)) continue;
                    return true;
                }
            }
            return false;
        }

        bool StartFeud(Citizen a, Citizen b, int cause, int slot)
        {
            // kin take sides
            Citizen ka = null, kb = null;
            foreach (var c in Citizens)
            {
                if (!c.IsActive || c.AgeYears(Time) < 14) continue;
                if (ka == null && c.id != a.id && c.familyName == a.familyName) ka = c;
                if (kb == null && c.id != b.id && c.familyName == b.familyName) kb = c;
            }
            if (ka == null && kb == null) return false;
            var e = LifeRecord(SimEventType.Feud, Words(slot, $"The {a.familyName}s and the {b.familyName}s are feuding", $"A feud: {a.familyName} against {b.familyName}", $"Bad blood between the {a.familyName} and {b.familyName} households"),
                Words(slot + 1, "Doors are slammed and greetings go unreturned.", "Cousins who used to share a pew now sit apart.", "Insults are painted on a fence overnight."), 2,
                C(cause), C(a.id, b.id), PositionNow(a));
            if (ka != null) { AdjustAffinity(ka, b, -25, e.id); if (ka.Rel(b.id)?.affinity <= -30) MakeRivals(ka, b, e.id); }
            if (kb != null) { AdjustAffinity(kb, a, -25, e.id); if (kb.Rel(a.id)?.affinity <= -30) MakeRivals(kb, a, e.id); }
            return true;
        }

        bool Reconcile(long day, int slot)
        {
            foreach (var a in Citizens)
            {
                if (!a.IsActive || !IsAwakeOutside(a) || !(a.Has(Trait.Kind) || a.Has(Trait.Pious))) continue;
                foreach (var kv in a.relations)
                {
                    if (kv.Value.kind != RelationKind.Rival) continue;
                    var b = GetCitizen(kv.Key);
                    if (b == null || !b.IsActive) continue;
                    var e = LifeRecord(SimEventType.Meeting, Words(slot, $"{a.Name} makes peace with {b.Name}", $"{a.Name} and {b.Name} shake hands at last", $"An apology: {a.Name} to {b.Name}"),
                        Words(slot + 1, "It takes a whole jug of cider.", "The priest pretends not to have arranged it.", "Neither says sorry, exactly. Both mean it."), 2, C(kv.Value.causeEventId), C(a.id, b.id), PositionNow(a));
                    var r1 = EnsureRelation(a, b); var r2 = EnsureRelation(b, a);
                    r1.kind = r2.kind = RelationKind.Acquaintance; r1.affinity = r2.affinity = 10; r1.causeEventId = r2.causeEventId = e.id;
                    return true;
                }
            }
            return false;
        }

        bool BarnRaising(List<Citizen> outside, long day, int slot)
        {
            var site = ActiveProjectSite();
            if (site == null || outside.Count < 3) return false;
            var a = Pick(outside, day, slot, 30);
            var e = LifeRecord(SimEventType.Construction, Words(slot, $"Neighbours help raise {site.name}", $"Many hands at {site.name}", $"{a.Name} rallies the village to build {site.name}"),
                Words(slot + 1, "Beams go up to a work song.", "By sundown the walls are a head higher.", "Someone brings bread; someone else brings a fiddle."), 2, null, C(a.id), site.pos);
            site.buildProgress = Math.Min(0.99f, site.buildProgress + 0.3f);
            int helped = 0;
            foreach (var o in outside) if (helped < 3 && o.id != a.id && Vec2.Distance(PositionNow(o), site.pos) < 40f) { AdjustAffinity(a, o, 8, e.id); helped++; }
            return true;
        }

        bool LostChild(List<Citizen> outside, long day, int slot)
        {
            if (SimTime.HourOfDay(Time) > 18) return false;
            var kid = Pick(Kids(true), day, slot, 31);
            if (kid == null) return false;
            var e = LifeRecord(SimEventType.Mishap, Words(slot, $"{kid.Name} is missing!", $"Where is {kid.Name}?", $"{kid.Name} has wandered off"),
                Words(slot + 1, "Neighbours fan out across the fields calling a name.", "The search spreads to the riverbank.", "Even the dog joins the search."), 2, null, C(kid.id), PositionNow(kid));
            Interrupt(kid, ActivityKind.Distracted, 50 * SimTime.Minute, e.id);
            var finder = Pick(outside.FindAll(c => c.Has(Trait.Brave) || c.Has(Trait.Kind)), day, slot, 32) ?? Pick(outside, day, slot, 33);
            if (finder != null) Schedule(Time + 45 * SimTime.Minute, TaskKind.LifeFollow, (int)LifeFollowKind.ChildFound, (finder.id << 16) | kid.id, e.id);
            return true;
        }

        bool BeeSwarm(List<Citizen> outside, long day, int slot)
        {
            var a = Pick(outside, day, slot, 34);
            if (a == null || SimTime.SeasonOf(Time) == Season.Winter) return false;
            var e = LifeRecord(SimEventType.Mishap, Words(slot, $"A swarm of bees chases {a.Name}", $"Bees! {a.Name} runs for the river", $"{a.Name} disturbs a wild hive"),
                Words(slot + 1, "Arms flailing, hat lost, dignity gone.", "The swarm settles in the chapel eaves.", "Nobody stops laughing for an hour."), 2, null, C(a.id), PositionNow(a), Look.Bees);
            if (Mischief) { RunFrom(a, PositionNow(a), e.id, 12, "Well"); Schedule(Time + 40, TaskKind.Collide, a.id, e.id, 0); }
            else Interrupt(a, ActivityKind.Flee, 10 * SimTime.Minute, e.id);
            var helper = Nearest(a, outside, 25f);
            if (helper != null) Meet(helper, a, e.id, "helps pick the stings out of", false);
            return true;
        }

        bool FoxRaid(long day, int slot, bool night)
        {
            var farms = Adults(false).FindAll(c => c.occupation == Occupation.Farmer || c.occupation == Occupation.Shepherd);
            var a = Pick(farms, day, slot, 35);
            if (a == null) return false;
            var e = LifeRecord(SimEventType.FoodLoss, night ? Words(slot, $"A fox gets into {a.Name}'s hen house", "Feathers in the moonlight: a fox raid", $"{a.Name} wakes to squawking") : Words(slot, $"{a.Name} chases a fox from the hens", $"A fox in broad daylight at {a.Name}'s", $"{a.Name} loses two hens to a fox"),
                Words(slot + 1, "Three hens fewer by morning.", "The fox gets away with a fat one.", "The rooster is never quite the same."), 2, null, C(a.id), a.activity != null ? PositionNow(a) : (Vec2?)null);
            Food = Math.Max(0, Food - 1.5f); LastFoodLossEventId = e.id;
            return true;
        }

        bool OldTale(List<Citizen> outside, long day, int slot)
        {
            var elder = Pick(outside.FindAll(c => c.AgeYears(Time) >= 55), day, slot, 36);
            if (elder == null) return false;
            var kid = Nearest(elder, Kids(true), 30f);
            if (kid == null) return false;
            string tale = Words(slot, "the winter the river froze solid", "the giant who built the old wall", "the night the stars fell", "a duel fought over a pie");
            var e = LifeRecord(SimEventType.Meeting, Words(slot + 1, $"{elder.Name} tells {kid.Name} about {tale}", $"A story by the well: {elder.firstName} and {kid.firstName}", $"{kid.Name} listens wide-eyed to {elder.Name}"),
                "Some of it might even be true.", 2, null, C(elder.id, kid.id), PositionNow(elder));
            kid.lore += 1.5f;
            AdjustAffinity(elder, kid, 12, e.id);
            return true;
        }

        bool Fever(long day, int slot)
        {
            var a = Pick(Adults(false).FindAll(c => c.injuredUntilDay < day), day, slot, 37);
            if (a == null) return false;
            var e = LifeRecord(SimEventType.Injury, Words(slot, $"{a.Name} takes to bed with a fever", $"{a.Name} falls ill", $"A chill lays {a.Name} low"),
                Words(slot + 1, "Neighbours leave soup on the step.", "The priest calls with a blessing and a blanket.", "Two days of broth and grumbling."), 2, null, C(a.id), null);
            a.injuredUntilDay = (int)day + 1;
            Replan(a);
            var carer = Pick(Adults(true).FindAll(o => o.id != a.id && (o.Has(Trait.Kind) || AreFamily(o, a))), day, slot, 38);
            if (carer != null) AdjustAffinity(carer, a, 12, e.id);
            Schedule(Time + 30 * SimTime.Hour, TaskKind.LifeFollow, (int)LifeFollowKind.Recovery, a.id << 16, e.id);
            return true;
        }

        bool SuddenShower(long day, int slot)
        {
            if (Weather != Weather.Clear && Weather != Weather.Cloudy) return false;
            if (SimTime.SeasonOf(Time) == Season.Winter || Scenario.isRush) return false;
            Weather = Weather.Rain;
            LifeRecord(SimEventType.Storm, Words(slot, "A sudden shower soaks the vale", "Rain out of a clear sky", "A cloudburst sends everyone running"),
                Words(slot + 1, "Doorways fill with laughing, dripping people.", "The washing is ruined. The crops are grateful.", "The green turns to mud in minutes."), 2, null, null, NodePos("Green"));
            return true;
        }

        bool BakeryMishap(List<Citizen> outside, long day, int slot)
        {
            var a = Pick(outside, day, slot, 39);
            if (a == null) return false;
            var b = Nearest(a, outside, 25f);
            var e = LifeRecord(SimEventType.Mishap, Words(slot, $"{a.Name} drops a fresh pie in the lane", $"A pie meets the mud: {a.Name}'s bad luck", $"{a.Name} trips with a tray of loaves"),
                b != null ? $"{b.firstName} helps save what can be saved." : "The dogs are delighted.", 2, null, b != null ? C(a.id, b.id) : C(a.id), PositionNow(a));
            Food = Math.Max(0, Food - 0.5f);
            if (b != null) AdjustAffinity(a, b, 6, e.id);
            return true;
        }

        bool TavernSong(List<Citizen> outside, long day, int slot)
        {
            double h = SimTime.HourOfDay(Time);
            if (h < 17 || h >= 21.5) return false;
            var a = Pick(outside, day, slot, 40);
            if (a == null) return false;
            var b = Nearest(a, outside, 30f);
            string song = Words(slot, "\"The Miller's Lost Mule\"", "\"Down by the Thistle Water\"", "a song nobody admits to writing", "\"Three Geese and a Grudge\"");
            var e = LifeRecord(SimEventType.Celebration, Words(slot + 1, $"{a.Name} sings {song} at the Crooked Kettle", $"A song at the tavern: {a.Name}", $"{a.Name} leads the tavern in {song}"),
                b != null ? $"{b.firstName} joins the chorus, badly." : "Everyone joins the chorus.", 2, null, b != null ? C(a.id, b.id) : C(a.id), NodePos("Tavern"));
            if (b != null) AdjustAffinity(a, b, 10, e.id);
            a.mood = Math.Min(1, a.mood + 0.1f);
            return true;
        }

        // ------------------------------------------------------------------ newcomers and growth

        Citizen Newcomer(long day, int salt, int ageMin, int ageMax, string family, bool female, Occupation occ)
        {
            var names = female ? NameBank.Female : NameBank.Male;
            string first = UniqueFirstName(names[Rand.Range(0, names.Length, Seed, day, salt, 1, (int)Salt.Settler)], female);
            int age = Rand.Range(ageMin, ageMax + 1, Seed, day, salt, 2, (int)Salt.Settler);
            var traits = RollTraits(k => Rand.U01(Seed, day, salt, 10 + k, (int)Salt.Settler), 2);
            var c = new Citizen
            {
                id = Citizens.Count, firstName = first, familyName = family, female = female,
                birthTime = Time - (long)age * SimTime.Year - Rand.Range(0, SimTime.DaysPerYear, Seed, day, salt, 3, (int)Salt.Settler) * SimTime.Day,
                occupation = occ, traits = traits, homeBuildingId = -1,
                craft = Rand.RangeF(5, 25, Seed, day, salt, 4, (int)Salt.Settler), lore = Rand.RangeF(3, 20, Seed, day, salt, 5, (int)Salt.Settler),
                charm = Rand.RangeF(10, 50, Seed, day, salt, 6, (int)Salt.Settler), strength = Rand.RangeF(20, 60, Seed, day, salt, 7, (int)Salt.Settler),
                wealth = Rand.Range(4, 20, Seed, day, salt, 8, (int)Salt.Settler), skinTone = Rand.Range(0, 6, Seed, day, salt, 9, (int)Salt.Settler),
                hairColor = Rand.Range(0, 7, Seed, day, salt, 10, (int)Salt.Settler), outfitSeed = Rand.Range(0, 100000, Seed, day, salt, 11, (int)Salt.Settler),
            };
            if (age < 14) { c.craft *= 0.3f; c.lore *= 0.4f; }
            Citizens.Add(c);
            return c;
        }

        void HouseNewcomers(List<Citizen> family, int cause)
        {
            foreach (var h in Buildings)
                if (h.type == BuildingType.House && h.Complete && !h.destroyed && Residents(h.id) == 0)
                { foreach (var c in family) c.homeBuildingId = h.id; return; }
            // no empty cottage: they lodge at the tavern while a new one goes up
            var house = NewHouse(cause);
            if (house != null) house.ownerFamilyId = family[0].id;
        }

        void Welcome(List<Citizen> family)
        {
            foreach (var c in family)
            {
                if (c.AgeYears(Time) >= 14) AssignWorkNode(c);
                Decide(c);
            }
            CheckPopulationMilestone();
        }

        bool Traveller(long day, int slot)
        {
            if (_arrivalsToday >= 1 || Population >= Scenario.growthCap) return false;
            double h = SimTime.HourOfDay(Time);
            if (h < 8 || h > 18) return false;
            Occupation[] jobs = { Occupation.Builder, Occupation.Farmer, Occupation.Woodcutter, Occupation.Fisher, Occupation.Shepherd };
            var occ = jobs[Rand.Range(0, jobs.Length, Seed, day, slot, 50, (int)Salt.Settler)];
            bool female = Rand.Chance(0.5, Seed, day, slot, 51, (int)Salt.Settler);
            string family = NameBank.Family[Rand.Range(0, NameBank.Family.Length, Seed, day, slot, 52, (int)Salt.Settler)];
            var c = Newcomer(day, slot * 10 + 1, 19, 38, family, female, occ);
            var e = LifeRecord(SimEventType.Arrival, Words(slot, $"A traveller, {c.Name}, arrives in the vale", $"{c.Name} comes over the east bridge to stay", $"A new face: {c.Name} the {occ.ToString().ToLowerInvariant()}"),
                Words(slot + 1, "With a pack, a pair of good boots and no plans to leave.", "Looking for work, and maybe for somewhere to belong.", "The gossips have a new subject by noon."), 2, null, C(c.id), NodePos("EastGate"));
            Remember(c, "Arrived in Thistlewick Vale", e.id);
            HouseNewcomers(new List<Citizen> { c }, e.id);
            Welcome(new List<Citizen> { c });
            _arrivalsToday++;
            return true;
        }

        bool SettlerFamily(long day, int slot)
        {
            // early on, a family arrives every day or two: the village visibly grows
            if ((_arrivalsToday >= 1 && slot != SettlerSlot) || Population >= Scenario.growthCap || _settlerFamilies >= 3 + (int)(day / 5)) return false;
            double h = SimTime.HourOfDay(Time);
            if (h < 8 || h > 17 || FreeLots.Count == 0) return false;
            string family = NameBank.Family[Rand.Range(0, NameBank.Family.Length, Seed, day, slot, 60, (int)Salt.Settler)];
            var a = Newcomer(day, slot * 10 + 2, 24, 40, family, false, Rand.Chance(0.5, Seed, day, slot, 61, (int)Salt.Settler) ? Occupation.Builder : Occupation.Farmer);
            var b = Newcomer(day, slot * 10 + 3, 22, 38, family, true, Rand.Chance(0.5, Seed, day, slot, 62, (int)Salt.Settler) ? Occupation.Farmer : Occupation.Woodcutter);
            var fam = new List<Citizen> { a, b };
            if (Rand.Chance(0.6, Seed, day, slot, 63, (int)Salt.Settler)) fam.Add(Newcomer(day, slot * 10 + 4, 5, 11, family, Rand.Chance(0.5, Seed, day, slot, 64, (int)Salt.Settler), Occupation.Child));
            var e = LifeRecord(SimEventType.Arrival, Words(slot, $"The {family} family settles in the vale", $"A cart of settlers: the {family}s", $"New neighbours: the {family}s arrive"),
                Words(slot + 1, "A plot is marked out and the first timbers are cut.", "They bring a cow, a cradle and a great deal of furniture.", "Everyone pretends not to stare at the cart."), 2, null, fam.ConvertAll(c => c.id).ToArray(), NodePos("EastGate"));
            Marry(a, b, e.id);
            if (fam.Count == 3) Parent(fam[2], b, a);
            foreach (var c in fam) Remember(c, "Arrived in Thistlewick Vale", e.id);
            HouseNewcomers(fam, e.id);
            Welcome(fam);
            _arrivalsToday++; _settlerFamilies++;
            return true;
        }

        // ------------------------------------------------------------------ night templates

        bool NightThief(long day, int slot)
        {
            var thief = Pick(Adults(false).FindAll(c => c.Has(Trait.Greedy) || c.Has(Trait.Reckless)), day, slot, 70);
            if (thief == null) return false;
            var victim = Pick(Adults(false).FindAll(c => c.id != thief.id && c.wealth >= 5 && !AreFamily(c, thief)), day, slot, 71);
            if (victim == null) return false;
            int amount = Math.Min(victim.wealth, 8);
            victim.wealth -= amount; thief.wealth += amount;
            var e = LifeRecord(SimEventType.Theft, Words(slot, $"A thief creeps into {victim.Name}'s house", $"Night theft: {victim.Name} is robbed", $"Someone takes {victim.Name}'s savings in the night"),
                Words(slot + 1, "Muddy bootprints lead toward the tavern.", "The dog barked once, then nothing.", "Only the coin box is gone."), 2, null, C(victim.id, thief.id), null);
            Remember(victim, "Was robbed in the night", e.id);
            if (Rand.Chance(0.6, Seed, day, slot, 72, (int)Salt.Life))
                Schedule(SimTime.At(SimTime.DayIndex(Time + 6 * SimTime.Hour) * SimTime.Day, 9.5), TaskKind.LifeFollow, (int)LifeFollowKind.Accusation, (victim.id << 16) | thief.id, e.id);
            return true;
        }

        bool MoonlitTryst(long day, int slot)
        {
            foreach (var a in Citizens)
            {
                if (!a.IsActive) continue;
                foreach (var kv in a.relations)
                {
                    if (kv.Value.kind != RelationKind.Courting) continue;
                    var b = GetCitizen(kv.Key);
                    if (b == null || !b.IsActive || !Rand.Chance(0.5, Seed, day, slot, a.id, (int)Salt.Life)) continue;
                    var e = LifeRecord(SimEventType.Courtship, Words(slot, $"{a.Name} and {b.Name} meet by moonlight", $"A secret walk: {a.Name} and {b.Name}", $"Two lanterns by the river: {a.Name} and {b.Name}"),
                        Words(slot + 1, "They think nobody saw. Somebody always sees.", "They talk until the owls go quiet.", "A promise is made under the old oak."), 2, C(kv.Value.causeEventId), C(a.id, b.id), NodePos("Riverbank"));
                    AdjustAffinity(a, b, 14, e.id);
                    return true;
                }
            }
            return false;
        }

        bool RestlessNight(long day, int slot)
        {
            var houses = Buildings.FindAll(h => h.type == BuildingType.House && h.Complete && Residents(h.id) >= 3);
            var h0 = Pick(houses, day, slot, 73);
            if (h0 == null) return false;
            LifeRecord(SimEventType.Mishap, Words(slot, $"Nobody sleeps at {h0.name}", $"A long night at {h0.name}", $"Candles burn late at {h0.name}"),
                Words(slot + 1, "The baby is teething and the whole lane knows it.", "Someone snores like a millstone.", "A ghost story told after supper was a mistake."), 2, null, null, h0.pos);
            foreach (var c in Citizens) if (c.IsActive && c.homeBuildingId == h0.id) c.mood = Math.Max(0, c.mood - 0.05f);
            return true;
        }

        bool NightThunder(long day, int slot)
        {
            if (Weather == Weather.Snow || SimTime.SeasonOf(Time) == Season.Winter || Scenario.isRush) return false;
            Weather = Weather.Storm;
            LifeRecord(SimEventType.Storm, Words(slot, "Thunder rolls over the vale", "A storm breaks in the night", "Lightning shows the hills white"),
                Words(slot + 1, "Shutters bang; dogs howl; the river rises a hand's width.", "By morning the lanes are rivers of mud.", "Every child in the vale is in their parents' bed."), 2, null, null, NodePos("Green"));
            return true;
        }

        // ------------------------------------------------------------------ follow-ups: how one event leads to the next

        void LifeFollow(int kind, int pair, int cause)
        {
            var a = GetCitizen(pair >> 16);
            var b = GetCitizen(pair & 0xFFFF);
            switch ((LifeFollowKind)kind)
            {
                case LifeFollowKind.ChildFound:
                    if (a == null || b == null || !a.IsActive || !b.IsActive) return;
                    var found = LifeRecord(SimEventType.Heroism, Words(3, $"{a.Name} finds {b.Name}", $"Found safe: {a.Name} brings {b.Name} home", $"{b.Name} is found by {a.Name}"),
                        Words(4, "Muddy, hungry and perfectly fine.", "Asleep in a hay barn, of course.", "Chasing frogs at the river's edge."), 2, C(cause), C(a.id, b.id), PositionNow(b));
                    a.fame += 1; AdjustAffinity(a, b, 20, found.id);
                    break;
                case LifeFollowKind.Accusation:
                    if (a == null || b == null || !a.IsActive || !b.IsActive) return;
                    var acc = LifeRecord(SimEventType.Rivalry, Words(5, $"{a.Name} accuses {b.Name} of theft", $"\"Thief!\" {a.Name} confronts {b.Name}", $"{a.Name} names {b.Name} as the thief"),
                        Words(6, "In front of half the village.", $"{b.firstName} denies everything, loudly.", "The Elder is asked to judge."), 2, C(cause), C(a.id, b.id), a.activity != null ? PositionNow(a) : (Vec2?)null);
                    AdjustAffinity(a, b, -45, acc.id);
                    MakeRivals(a, b, acc.id);
                    b.fame = Math.Max(0, b.fame - 1);
                    break;
                case LifeFollowKind.Feud:
                    if (a == null || b == null || !a.IsActive || !b.IsActive) return;
                    StartFeud(a, b, cause, 7);
                    break;
                case LifeFollowKind.Recovery:
                    if (a == null || !a.IsActive) return;
                    LifeRecord(SimEventType.Mishap, $"{a.Name} is back on their feet", Words(8, "Pale, hungry and glad of the sun.", "First stop: the bakery.", "Thanks are owed to several neighbours."), 1, C(cause), C(a.id), null);
                    break;
            }
        }

        // ------------------------------------------------------------------ town days

        void RunTownEvent(int dayTag)
        {
            long day = SimTime.DayIndex(Time);
            TownKind[] kinds = { TownKind.Fair, TownKind.Flood, TownKind.Plague, TownKind.RoyalVisit };
            int k = Rand.Range(0, kinds.Length, Seed, day, 0, 0, (int)Salt.Town);
            var kind = kinds[k];
            if (kind == _lastTown) kind = kinds[(k + 1) % kinds.Length];
            if (day == 0) kind = TownKind.Fair; // the first day opens with a fair: people, stalls, chances
            if (kind == TownKind.Flood && SimTime.SeasonOf(Time) == Season.Winter) kind = TownKind.RoyalVisit;
            _lastTown = kind;
            TownToday = kind; TownDay = day;
            var green = NodePos("Green");
            SimEvent e;
            switch (kind)
            {
                case TownKind.Fair:
                    e = LifeRecord(SimEventType.TownEvent, Words(1, "Fair day in Thistlewick!", "The travelling fair comes to the vale", "Stalls and bunting: it's fair day"),
                        "Pedlars, a juggler and a pig on a lead. Everyone gathers on the green this afternoon.", 3, null, null, green);
                    SpawnGroundItem(ItemType.Coin, green + new Vec2(3.5f, -2f), e.id);
                    SpawnGroundItem(ItemType.Feather, green + new Vec2(-4f, 2.5f), e.id);
                    if (Rand.Chance(0.5, Seed, day, 1, 0, (int)Salt.Town)) SpawnGroundItem(ItemType.Gear, green + new Vec2(1f, 4f), e.id); // a tinker's stall loses a part
                    break;
                case TownKind.Flood:
                    e = LifeRecord(SimEventType.TownEvent, Words(2, "The river breaks its banks!", "Flood in the low fields", "The Thistle Water rises over the meadows"),
                        "The lower fields go under. Farmers and fishers sandbag the bank all morning.", 3, null, null, NodePos("Riverbank"));
                    Food = Math.Max(0, Food - 8); LastFoodLossEventId = e.id;
                    var bank = NodePos("Riverbank");
                    SpawnGroundItem(ItemType.Coin, bank + new Vec2(4f, 6f), e.id);
                    SpawnGroundItem(ItemType.Key, bank + new Vec2(-5f, 4f), e.id);
                    var kidNear = Kids(true).Find(c => Vec2.Distance(PositionNow(c), bank) < 40f);
                    var hero = Adults(true).Find(c => c.Has(Trait.Brave));
                    if (kidNear != null && hero != null)
                    {
                        var r = LifeRecord(SimEventType.Rescue, $"{hero.Name} pulls {kidNear.Name} from the flood", "Waist-deep in brown water, and not a moment too soon.", 3, C(e.id), C(hero.id, kidNear.id), bank);
                        hero.fame += 2; AdjustAffinity(hero, kidNear, 25, r.id);
                    }
                    break;
                case TownKind.Plague:
                    e = LifeRecord(SimEventType.TownEvent, Words(3, "A cough goes round the vale", "Plague scare in Thistlewick", "Fever fear: the vale stays indoors"),
                        "Doors close early. The priest walks the lanes with herbs and a long face.", 3, null, null, NodePos("Chapel"));
                    int sick = 0;
                    foreach (var c in Adults(false)) if (sick < 3 && Rand.Chance(0.15, Seed, day, c.id, 2, (int)Salt.Town)) { c.injuredUntilDay = (int)day + 1; sick++; }
                    // fear looks for someone to blame: the newest face in the vale
                    Citizen newest = null; foreach (var c in Citizens) if (c.IsActive && !c.offMapResident && c.AgeYears(Time) >= 16) newest = c;
                    var blamer = Pick(Adults(true).FindAll(c => c.Has(Trait.Timid) || c.Has(Trait.Greedy)), day, 0, 3);
                    if (newest != null && blamer != null && blamer.id != newest.id)
                    {
                        var bl = LifeRecord(SimEventType.Rivalry, $"{blamer.Name} blames {newest.Name} for the sickness", "Fear needs a face. It picks the newest one.", 2, C(e.id), C(blamer.id, newest.id), PositionNow(blamer));
                        AdjustAffinity(blamer, newest, -35, bl.id); MakeRivals(blamer, newest, bl.id);
                    }
                    break;
                default:
                    e = LifeRecord(SimEventType.TownEvent, Words(4, "A royal herald rides into the vale!", "Royal visit: the King's herald comes to Thistlewick", "Trumpets on the east road: a royal visit"),
                        "Everyone in their best clothes on the green by two o'clock. Someone has polished the well.", 3, null, null, green);
                    var elder = GetCitizen(ElderId);
                    if (elder != null && elder.IsActive) elder.fame += 3;
                    SpawnGroundItem(ItemType.Coin, green + new Vec2(-2f, -3.5f), e.id); // the herald's purse is lighter on the way out
                    break;
            }
            TownEventId = e.id;
            foreach (var c in Citizens) Replan(c);
        }

        /// <summary>Daily plans bend around town days (called from PlanFor).</summary>
        Plan? TownPlan(Citizen c, double h, long dayIdx, int home, int age, double bed, Func<double, long> At)
        {
            if (TownDay != dayIdx || TownToday == TownKind.None || c.offMapResident) return null;
            switch (TownToday)
            {
                case TownKind.Fair:
                case TownKind.RoyalVisit:
                    if (age >= 5 && h >= 13 && h < 17) return new Plan(ActivityKind.Festival, Nav["Green"], At(17));
                    break;
                case TownKind.Plague:
                    if (h >= 15 && h < bed) return new Plan(ActivityKind.Idle, home, At(bed));
                    break;
                case TownKind.Flood:
                    if (age >= 16 && h >= 10.5 && h < 14 && (c.occupation == Occupation.Farmer || c.occupation == Occupation.Fisher || c.occupation == Occupation.Shepherd))
                        return new Plan(ActivityKind.Fetch, Nav["Riverbank"], At(14));
                    break;
            }
            return null;
        }
    }
}
