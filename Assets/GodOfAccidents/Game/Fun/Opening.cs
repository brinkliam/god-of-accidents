using GOA.Sim;

namespace GOA.Game
{
    /// <summary>
    /// Finds the moment in a village's first morning when pushing the barrels goes best. The simulation is exact, so each
    /// push can be tried on a copy first: what happens to the copy is what will happen.
    /// </summary>
    public static class Opening
    {
        const int Enough = 5, MostTries = 12;

        /// <summary>
        /// Villages with a splendid first prank in them, for somebody's very first game: the seed, the minute of the first day
        /// to begin at, and how many go down. The sun shines on all of them until the evening. Found with SimBench (-goaScan
        /// 300) and checked by a test: change anything about how people live and they have to be looked for again.
        /// </summary>
        public static readonly (ulong seed, int minute, int fell)[] Picked =
        {
            (159, 740, 12), (340, 740, 12), (92, 740, 11), (641, 740, 11), (898, 740, 11), (640, 740, 10), (384, 740, 10), (708, 740, 10), (765, 740, 10), (53, 745, 10),
            (284, 740, 10), (661, 740, 10), (781, 740, 10), (318, 740, 9), (5, 735, 9), (14, 740, 9), (197, 740, 9), (203, 735, 9), (245, 740, 9), (286, 740, 9),
        };

        /// <summary>One of the picked villages.</summary>
        public static ulong PickSeed(ulong any) => Picked.Length == 0 ? any : Picked[(int)(any % (ulong)Picked.Length)].seed;

        public static Prop Barrels(World w)
        {
            foreach (var p in w.Props) if (p.type == PropType.Barrels) return p;
            return null;
        }

        /// <summary>A village from before there was anything to push.</summary>
        public static bool FromBefore(Timeline t) => t.Inputs.Exists(i => i.kind == InputKind.Upgrade);

        /// <summary>
        /// Whether somebody who left in the middle of the introduction begins it again. Only while there is nothing to lose: on
        /// the first day of a free village, with no more done in it than the introduction asks for.
        /// </summary>
        public static bool WorthBeginningAgain(Timeline t)
        {
            if (t.Scenario.id != "sandbox" || t.World.Time >= World.StartTime + SimTime.Day || FromBefore(t)) return false;
            int done = 0, hits = 0;
            foreach (var i in t.Inputs)
                if (i.kind == InputKind.Power) done++;
                else if (i.kind == InputKind.Hand && ((HandStep)(int)i.amount == HandStep.Person || (HandStep)(int)i.amount == HandStep.Thing)) hits++;
            return done < 5 && hits < 15;
        }

        /// <summary>
        /// Walks the world through its morning. Without `careful` it stops as soon as anybody is near the barrels; with it, it
        /// stops at the first moment that topples enough people, or walks on to noon and names the best moment it saw.
        /// </summary>
        public static (long at, int fell) Find(World w, bool careful)
        {
            if (careful) foreach (var p in Picked) if (p.seed == w.Seed) { w.AdvanceTo(p.minute * SimTime.Minute); return (w.Time, p.fell); }
            var barrels = Barrels(w);
            long until = World.StartTime + 6 * SimTime.Hour, bestAt = -1;
            w.AdvanceTo(World.StartTime + 100 * SimTime.Minute);
            int best = 0, tries = 0;
            for (; barrels != null && w.Time < until && tries < MostTries; w.AdvanceTo(w.Time + 5 * SimTime.Minute))
            {
                int near = w.InReach(barrels);
                if (near < 2) continue;
                if (!careful) return (w.Time, 0);
                if (near < 3 && best > 0) continue;
                tries++;
                int fell = Try(w, barrels);
                if (fell > best) { best = fell; bestAt = w.Time; }
                if (fell >= Enough) break;
            }
            return (bestAt, best);
        }

        /// <summary>How many people one push would topple, tried on a copy of the world.</summary>
        public static int Try(World w, Prop toy)
        {
            var copy = World.FromSnapshot(w.ToSnapshot());
            int before = copy.Ledger.Count, fell = 0;
            copy.Apply(PlayerInput.Nudge(toy.id, toy.pos));
            copy.AdvanceTo(copy.Time + 12 * SimTime.Minute);
            for (int i = before; i < copy.Ledger.Count; i++) if (ScoreKeeper.IsFall(copy.Ledger.Events[i])) fell++;
            return fell;
        }
    }
}
