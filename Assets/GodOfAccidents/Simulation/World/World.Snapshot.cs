using System;
using System.Collections.Generic;

namespace GOA.Sim
{
    /// <summary>
    /// The whole world as bytes. A restored world is indistinguishable from the one that was saved: carried on from
    /// here, both live exactly the same history. Loading, branching and rewinding start from one of these instead of
    /// living every year again from the first morning.
    ///
    /// Adding a field to the simulation? Add it here too (a test compares every field and will fail if you forget).
    /// Old saves must stay readable: bump SnapshotVersion and read the new field only if a.Version is new enough.
    /// </summary>
    public sealed partial class World
    {
        public const int SnapshotVersion = 2;   // 2: mischief
        const int Magic = 0x474F41;   // "GOA"

        public byte[] ToSnapshot()
        {
            var a = new Archive { Version = SnapshotVersion };
            a.Mark(Magic);
            a.I(SnapshotVersion);
            a.U(Seed);
            a.S(Scenario.id);
            Sync(a);
            return a.ToArray();
        }

        /// <summary>Rebuild a world from its bytes. Throws FormatException if they are damaged or from a newer version.</summary>
        public static World FromSnapshot(byte[] data)
        {
            var a = new Archive(data);
            a.Mark(Magic);
            a.Version = a.I(0);
            if (a.Version < 1 || a.Version > SnapshotVersion) throw new FormatException("This world was saved by a newer version of the game.");
            ulong seed = a.U(0);
            var w = new World(seed, ScenarioDef.Get(a.S(null)), 1, false);   // (its own edition of the rules is read below)
            w.Sync(a);
            if (!a.AtEnd) throw new FormatException("The saved world has something left over.");
            return w;
        }

        void Sync(Archive a)
        {
            Time = a.L(Time);
            a.Mark(1);
            Ledger.Sync(a);
            _queue.Sync(a);
            Nav.Sync(a);

            a.Mark(2);
            a.List(Citizens, c => Sync(a, c ?? new Citizen()));
            a.List(Buildings, b => Sync(a, b ?? new Building()));
            a.List(Props, p => Sync(a, p ?? new Prop()));
            a.List(Fires, f => Sync(a, f ?? new Fire()));
            a.List(Glimmers, g =>
            {
                g ??= new Glimmer();
                g.pos = a.V(g.pos); g.until = a.L(g.until); g.citizenId = a.I(g.citizenId); g.causeEventId = a.I(g.causeEventId);
                return g;
            });
            a.List(Birds, b =>
            {
                b ??= new BirdFlight();
                b.from = a.V(b.from); b.to = a.V(b.to); b.start = a.L(b.start); b.end = a.L(b.end);
                b.item = (ItemType)a.I((int)b.item); b.causeEventId = a.I(b.causeEventId); b.landed = a.B(b.landed);
                if (a.Version >= 2) b.targetId = a.I(b.targetId);
                return b;
            });
            a.List(Projects, p =>
            {
                p ??= new ConstructionProject();
                p.buildingId = a.I(p.buildingId); p.causeEventId = a.I(p.causeEventId); p.begun = a.B(p.begun);
                return p;
            });
            a.List(FreeLots, l => { l.pos = a.V(l.pos); l.linkNode = a.S(l.linkNode); return l; });

            a.Mark(3);
            a.Set(Techs, a.S);
            a.Map(TechEvents, a.S, a.I);
            a.List(Chronicle, a.I);
            a.Map(PropVersion, a.I, a.I);
            Food = a.F(Food); Wood = a.F(Wood); FoodPrice = a.F(FoodPrice);
            Era = (Era)a.I((int)Era); EraEventId = a.I(EraEventId);
            Policy = (Policy)a.I((int)Policy); PolicyEventId = a.I(PolicyEventId);
            ElderId = a.I(ElderId);
            Weather = (Weather)a.I((int)Weather); WindDir = a.V(WindDir); WindStrength = a.F(WindStrength);
            Gust = a.Maybe(Gust, g =>
            {
                g ??= new WindGust();
                g.origin = a.V(g.origin); g.dir = a.V(g.dir); g.strength = a.F(g.strength);
                g.start = a.L(g.start); g.end = a.L(g.end); g.causeEventId = a.I(g.causeEventId);
                return g;
            });
            Cart = a.Maybe(Cart, c =>
            {
                c ??= new CartRoll();
                c.from = a.V(c.from); c.to = a.V(c.to); c.start = a.L(c.start); c.end = a.L(c.end);
                c.causeEventId = a.I(c.causeEventId); c.done = a.B(c.done);
                return c;
            });
            Energy = a.F(Energy); InterventionCount = a.I(InterventionCount);
            ScarcityEventId = a.I(ScarcityEventId); FamineEventId = a.I(FamineEventId);
            LastFoodLossEventId = a.I(LastFoodLossEventId); ProsperityEventId = a.I(ProsperityEventId);
            WellBroken = a.B(WellBroken); WellBrokenEventId = a.I(WellBrokenEventId);
            HighestPopulationMilestone = a.I(HighestPopulationMilestone); Prosperity = a.F(Prosperity);

            a.Mark(4);
            a.Map(_directives, a.I, d =>
            {
                d ??= new Directive();
                d.kind = (ActivityKind)a.I((int)d.kind); d.nodeId = a.I(d.nodeId); d.pos = a.V(d.pos);
                d.until = a.L(d.until); d.causeEventId = a.I(d.causeEventId); d.tag = a.I(d.tag);
                if (a.Version >= 2) d.haste = a.F(d.haste);
                return d;
            });
            a.Set(_cartHits, a.I);
            _shortfallDays = a.I(_shortfallDays); _lastPopMilestoneBirth = a.I(_lastPopMilestoneBirth); _lastBirthEvent = a.I(_lastBirthEvent);
            TownToday = (TownKind)a.I((int)TownToday); TownDay = a.L(TownDay); TownEventId = a.I(TownEventId);
            a.Map(_lifeUsedToday, a.I, a.I);
            _lifeDay = a.L(_lifeDay); _lastLifeTemplate = a.I(_lastLifeTemplate); _lastLifeLine = a.S(_lastLifeLine);
            _lastTown = (TownKind)a.I((int)_lastTown); _arrivalsToday = a.I(_arrivalsToday); _settlerFamilies = a.I(_settlerFamilies);
            a.Mark(5);
            if (a.Version < 2) return;

            Rules = a.I(Rules);
            a.List(Runners, r =>
            {
                r ??= new Runner();
                r.id = a.I(r.id); r.kind = (RunnerKind)a.I((int)r.kind); a.List(r.path, a.V); r.length = a.F(r.length); r.speed = a.F(r.speed);
                a.List(r.ahead, a.V); r.aim = a.I(r.aim); r.left = a.I(r.left);
                r.start = a.L(r.start); r.end = a.L(r.end); r.causeEventId = a.I(r.causeEventId); r.done = a.B(r.done); a.List(r.hit, a.I);
                return r;
            });
            a.List(Happenings, h =>
            {
                h ??= new Happening();
                h.id = a.I(h.id); h.kind = (HappeningKind)a.I((int)h.kind); h.pos = a.V(h.pos); h.radius = a.F(h.radius);
                h.start = a.L(h.start); h.until = a.L(h.until); h.causeEventId = a.I(h.causeEventId); a.List(h.hit, a.I);
                return h;
            });
            _nextMischief = a.I(_nextMischief); _nextAftermath = a.L(_nextAftermath);
            a.Map(_downUntil, a.I, a.L); a.Map(_toppled, a.I, a.I); a.Map(_refunds, a.I, a.F);
            a.Mark(6);
        }

        static Citizen Sync(Archive a, Citizen c)
        {
            c.id = a.I(c.id); c.firstName = a.S(c.firstName); c.familyName = a.S(c.familyName); c.female = a.B(c.female);
            c.birthTime = a.L(c.birthTime); c.alive = a.B(c.alive); c.emigrated = a.B(c.emigrated); c.deathTime = a.L(c.deathTime);
            c.motherId = a.I(c.motherId); c.fatherId = a.I(c.fatherId); c.spouseId = a.I(c.spouseId);
            a.List(c.children, a.I);
            c.occupation = (Occupation)a.I((int)c.occupation); c.traits = (Trait)a.I((int)c.traits);
            c.craft = a.F(c.craft); c.lore = a.F(c.lore); c.charm = a.F(c.charm); c.strength = a.F(c.strength);
            c.hunger = a.F(c.hunger); c.mood = a.F(c.mood); c.energy = a.F(c.energy);
            c.wealth = a.I(c.wealth); c.fame = a.I(c.fame);
            c.homeBuildingId = a.I(c.homeBuildingId); c.workNodeId = a.I(c.workNodeId); c.offMapResident = a.B(c.offMapResident);
            a.Map(c.relations, a.I, r =>
            {
                r ??= new Relation();
                r.otherId = a.I(r.otherId); r.affinity = a.F(r.affinity); r.kind = (RelationKind)a.I((int)r.kind); r.causeEventId = a.I(r.causeEventId);
                return r;
            });
            a.List(c.memories, m =>
            {
                m ??= new Memory();
                m.time = a.L(m.time); m.text = a.S(m.text); m.eventId = a.I(m.eventId);
                return m;
            });
            a.Map(c.marks, a.S, a.I);
            c.injuredUntilDay = a.I(c.injuredUntilDay); c.hungryDays = a.I(c.hungryDays); c.goal = a.S(c.goal);
            c.activity = a.Maybe(c.activity, x => Sync(a, x ?? new Activity()));
            c.activitySerial = a.I(c.activitySerial);
            c.carrying = (ItemType)a.I((int)c.carrying); c.carryingCause = a.I(c.carryingCause);
            c.cargo = a.S(c.cargo); c.cargoItem = (ItemType)a.I((int)c.cargoItem);
            c.occupationCause = a.I(c.occupationCause); c.birthCause = a.I(c.birthCause);
            a.List(c.renown, a.I);
            c.skinTone = a.I(c.skinTone); c.hairColor = a.I(c.hairColor); c.outfitSeed = a.I(c.outfitSeed);
            return c;
        }

        static Activity Sync(Archive a, Activity x)
        {
            x.kind = (ActivityKind)a.I((int)x.kind); x.start = a.L(x.start); x.end = a.L(x.end);
            x.nodeId = a.I(x.nodeId); x.position = a.V(x.position);
            x.path = a.Maybe(x.path, p => { p ??= new List<Vec2>(); a.List(p, a.V); return p; });
            x.pathLength = a.F(x.pathLength); x.followUp = (ActivityKind)a.I((int)x.followUp);
            x.followUpUntil = a.L(x.followUpUntil); x.followUpNode = a.I(x.followUpNode);
            x.serial = a.I(x.serial); x.causeEventId = a.I(x.causeEventId);
            if (a.Version >= 2) x.haste = a.F(x.haste);
            return x;
        }

        static Building Sync(Archive a, Building b)
        {
            b.id = a.I(b.id); b.type = (BuildingType)a.I((int)b.type); b.pos = a.V(b.pos); b.rotation = a.F(b.rotation); b.size = a.V(b.size);
            b.nodeId = a.I(b.nodeId); b.lotId = a.I(b.lotId); b.destroyed = a.B(b.destroyed); b.flammable = a.B(b.flammable);
            b.buildProgress = a.F(b.buildProgress); b.workRequired = a.F(b.workRequired); b.tier = a.I(b.tier);
            b.ownerFamilyId = a.I(b.ownerFamilyId); b.causeEventId = a.I(b.causeEventId); b.builtTime = a.L(b.builtTime);
            b.name = a.S(b.name); b.variant = a.I(b.variant);
            return b;
        }

        static Prop Sync(Archive a, Prop p)
        {
            p.id = a.I(p.id); p.type = (PropType)a.I((int)p.type); p.pos = a.V(p.pos); p.originalPos = a.V(p.originalPos);
            p.active = a.B(p.active); p.item = (ItemType)a.I((int)p.item); p.causeEventId = a.I(p.causeEventId);
            p.radius = a.F(p.radius); p.nudgeable = a.B(p.nudgeable); p.state = a.I(p.state);
            p.hoard = a.Maybe(p.hoard, h => { h ??= new List<ItemType>(); a.List(h, i => (ItemType)a.I((int)i)); return h; });
            p.label = a.S(p.label); p.placedTime = a.L(p.placedTime); p.ownerId = a.I(p.ownerId);
            return p;
        }

        static Fire Sync(Archive a, Fire f)
        {
            f.id = a.I(f.id); f.buildingId = a.I(f.buildingId); f.pos = a.V(f.pos); f.intensity = a.F(f.intensity); f.active = a.B(f.active);
            f.causeEventId = a.I(f.causeEventId); f.startTime = a.L(f.startTime); f.firefighters = a.I(f.firefighters); f.burnedAtMaxSince = a.L(f.burnedAtMaxSince);
            return f;
        }
    }
}
