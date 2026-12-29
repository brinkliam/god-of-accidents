using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using GOA.Sim;
using UnityEditor;

namespace GOA.EditorTools
{
    /// <summary>
    /// Times the simulation and prints a fingerprint of each world, so a change to the rules (or an optimisation that
    /// must not change them) can be compared before and after. Run it on every simulation change:
    ///   unity run . -- -executeMethod GOA.EditorTools.SimBench.Run -goaBenchOut Logs/bench.txt [-goaBenchYears 2]
    /// </summary>
    public static class SimBench
    {
        [MenuItem("God of Accidents/Benchmark Simulation")]
        public static void Run()
        {
            var args = Environment.GetCommandLineArgs();
            string Arg(string name, string fallback) { int i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback; }
            int years = int.Parse(Arg("-goaBenchYears", "2"));
            string path = Arg("-goaBenchOut", "Logs/bench.txt");
            var sb = new StringBuilder();

            // one world on its own for the timing...
            sb.AppendLine(Line(2026, "sandbox", years));
            sb.AppendLine(SnapshotLine(2026, "sandbox"));
            // ...then several at once for the fingerprints (their times are only a rough guide)
            var seeds = new (ulong seed, string scenario)[] { (7, "sandbox"), (99, "sandbox"), (1207, "forgotten_genius") };
            var tasks = new Task<string>[seeds.Length];
            for (int i = 0; i < seeds.Length; i++) { var s = seeds[i]; tasks[i] = Task.Run(() => Line(s.seed, s.scenario, years)); }
            Task.WaitAll(tasks);
            foreach (var t in tasks) sb.AppendLine(t.Result);

            // the same villages with toys and miracles in them (rules 2): their own fingerprints
            sb.AppendLine("rules 2 " + Line(2026, "sandbox", years, 2));
            int scan = int.Parse(Arg("-goaScan", "0"));
            var pranks = new Task<string>[] { Task.Run(() => scan > 0 ? "" : Openings(1000, 24)), Task.Run(() => PrankLines(2026)), Task.Run(() => PrankLines(7)) };
            Task.WaitAll(pranks);
            if (scan > 0) sb.AppendLine(Scan(1, scan));
            foreach (var t in pranks) sb.AppendLine(t.Result);
            int days = int.Parse(Arg("-goaPlay", "0"));
            if (days > 0) foreach (ulong seed in new ulong[] { 159, 7 }) sb.AppendLine(Pretend(seed, days, 9));
            int rounds = int.Parse(Arg("-goaRush", "0"));
            foreach (var needs in Arg("-goaRushNeeds", "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                GOA.Game.ScoreKeeper.RoundNeeds = float.Parse(needs);
                sb.AppendLine("a miracle takes " + needs).AppendLine(Rounds(rounds));
            }
            if (rounds != 0 && Arg("-goaRushNeeds", "") == "") sb.AppendLine(Rounds(rounds));
            File.WriteAllText(path, sb.ToString());
            UnityEngine.Debug.Log("[GOA] benchmark\n" + sb);
        }

        /// <summary>How long saving and restoring a world takes, how big it is, and whether it really carries on the same.</summary>
        static string SnapshotLine(ulong seed, string scenario)
        {
            var w = new World(seed, ScenarioDef.Get(scenario), 1);
            w.AdvanceTo(World.StartTime + 12 * SimTime.Day + 9 * SimTime.Hour);
            var bytes = w.ToSnapshot(); // warm up
            World.FromSnapshot(bytes);
            var sw = Stopwatch.StartNew();
            bytes = w.ToSnapshot();
            double save = sw.Elapsed.TotalMilliseconds;
            sw.Restart();
            var r = World.FromSnapshot(bytes);
            double load = sw.Elapsed.TotalMilliseconds;
            bool same = r.StateHash() == w.StateHash();
            w.AdvanceTo(w.Time + 5 * SimTime.Day);
            r.AdvanceTo(r.Time + 5 * SimTime.Day);
            return $"snapshot: {bytes.Length / 1024} KB, save {save:0.0} ms, load {load:0.0} ms, same now {same}, same five days on {r.StateHash() == w.StateHash()}";
        }

        /// <summary>How the guided first prank goes in a number of villages: when it happens and how many it topples.</summary>
        static string Openings(ulong first, int count)
        {
            var sb = new StringBuilder("first pranks (seed: time, toppled, milliseconds):");
            for (ulong s = first; s < first + (ulong)count; s++)
            {
                var sw = Stopwatch.StartNew();
                var (at, fell) = GOA.Game.Opening.Find(new World(s, ScenarioDef.Sandbox), true);
                sb.Append($"  {s}: {(at < 0 ? "none" : SimTime.FormatShort(at))}, {fell}, {sw.ElapsedMilliseconds}");
            }
            return sb.ToString();
        }

        /// <summary>Looks for villages with a splendid first prank in them, for Opening.Picked: the seed, the minute of the first day, how many go down.</summary>
        static string Scan(ulong first, int count)
        {
            var found = new System.Collections.Generic.List<(ulong seed, int minute, int fell, int number)>();
            Parallel.For(0, count, new ParallelOptions { MaxDegreeOfParallelism = 3 }, k =>
            {
                ulong s = first + (ulong)k;
                var w = new World(s, ScenarioDef.Sandbox);
                var toy = GOA.Game.Opening.Barrels(w);
                int best = 0, at = 0, promised = 0, tries = 0;
                for (long t = 8 * SimTime.Hour; t <= 15 * SimTime.Hour && tries < 16; t += 5 * SimTime.Minute)
                {
                    w.AdvanceTo(t);
                    int n = w.InReach(toy);
                    if (n < 3) continue;
                    tries++;
                    int fell = GOA.Game.Opening.Try(w, toy);
                    if (fell > best) { best = fell; at = (int)(t / SimTime.Minute); promised = n; }
                }
                w.AdvanceTo(19 * SimTime.Hour);
                if (w.Weather != Weather.Clear) return;   // nobody's first day should be a wet one
                lock (found) found.Add((s, at, best, promised));
            });
            found.Sort((a, b) => b.fell != a.fell ? b.fell.CompareTo(a.fell) : a.seed.CompareTo(b.seed));
            var sb = new StringBuilder("first pranks, best first (seed, minute, toppled; the number shown):");
            foreach (var f in found) if (f.fell >= 8) sb.Append($" ({f.seed}, {f.minute}, {f.fell}; {f.number})");
            return sb.ToString();
        }

        /// <summary>For every toy, each hour of two days: how many people the gold number promises, how many go down, and how many things come of it in all.</summary>
        static string PrankLines(ulong seed)
        {
            var sb = new StringBuilder($"pranks in village {seed} (promised>toppled/events, by the hour from 07:00):\n");
            var rows = new System.Collections.Generic.SortedDictionary<string, StringBuilder>();
            StringBuilder Row(string name) { if (!rows.TryGetValue(name, out var r)) rows[name] = r = new StringBuilder(name.PadRight(13)); return r; }
            var w = new World(seed, ScenarioDef.Sandbox);
            for (int day = 0; day < 2; day++)
            {
                for (int hour = 7; hour <= 20; hour++)
                {
                    w.AdvanceTo(day * SimTime.Day + hour * SimTime.Hour + 20 * SimTime.Minute);
                    var bytes = w.ToSnapshot();
                    foreach (var p in w.Props)
                    {
                        if (!World.IsToy(p.type)) continue;
                        int n = w.InReach(p);
                        Row(p.type.ToString()).Append(n == 0 ? "      -" : $" {n,2}>{Happened(bytes, x => x.Apply(PlayerInput.Nudge(p.id, p.pos)))}");
                    }
                    // each miracle goes where most people are
                    Vec2 best = default; int most = -1;
                    foreach (var c in w.Citizens) if (w.IsAwakeOutside(c)) { int k = 0; var at = w.PositionNow(c); foreach (var o in w.Citizens) if (w.IsAwakeOutside(o) && Vec2.Distance(w.PositionNow(o), at) < 14) k++; if (k > most) { most = k; best = at; } }
                    if (hour % 3 != 0 || most < 1) continue;
                    for (var m = PowerType.FrogRain; m <= PowerType.Stampede; m++) { var mm = m; Row("*" + m).Append($" {most,2}>{Happened(bytes, x => x.Apply(PlayerInput.Miracle(mm, best)))}"); }
                }
                foreach (var r in rows.Values) r.Append("  |");
            }
            foreach (var r in rows.Values) sb.AppendLine(r.ToString());
            return sb.ToString();
        }

        /// <summary>
        /// A pretend player, for setting the points: pushes whatever has the highest number, works every miracle they get
        /// where most people are, and waits a few seconds in between. Says what each of the village's days was worth.
        /// </summary>
        static string Pretend(ulong seed, int days, float pause)
        {
            var sb = new StringBuilder($"a pretend player in village {seed} (day: points, seconds of play, pranks, miracles, longest run, best run, rank):\n");
            GOA.Game.Profile.Pretend(new GOA.Game.ProfileData());
            try
            {
                var w = new World(seed, ScenarioDef.Sandbox);
                var score = new GOA.Game.ScoreKeeper();
                w.OnEvent += e => score.Event(w, e, true);
                int pranks = 0, miracles = 0, longest = 0, best = 0, turn = 0;
                score.OnRun += (n, p) => { longest = Math.Max(longest, n); best = Math.Max(best, p); };
                w.AdvanceTo(8 * SimTime.Hour);
                long before = 0;
                double real = 0, act = 3, dayBegan = 0;
                for (int day = 0; day < days;)
                {
                    const double Step = 0.2;
                    w.AdvanceTo(w.Time + (long)(120 * Step));
                    score.Tick((float)Step);
                    real += Step;
                    if (SimTime.HourOfDay(w.Time) >= 21.5)
                    {
                        score.End();
                        long points = GOA.Game.Profile.Data.points;
                        sb.AppendLine($"  {day + 1}: {points - before}, {real - dayBegan:0}, {pranks}, {miracles}, {longest}, {best}, {GOA.Game.Profile.Title(GOA.Game.Profile.Rank)}");
                        before = points; pranks = miracles = longest = best = 0; dayBegan = real; act = real + 3; day++;
                        w.AdvanceTo(SimTime.StartOfDay(w.Time) + SimTime.Day + 7 * SimTime.Hour);
                        continue;
                    }
                    if (score.Combo > 0) { act = Math.Max(act, real + pause); continue; }
                    if (real < act) continue;
                    if (score.Charged)
                    {
                        Vec2 at = default; int most = -1;
                        foreach (var c in w.Citizens) if (w.IsAwakeOutside(c)) { int k = 0; var p = w.PositionNow(c); foreach (var o in w.Citizens) if (w.IsAwakeOutside(o) && Vec2.Distance(w.PositionNow(o), p) < 14) k++; if (k > most) { most = k; at = p; } }
                        var open = new System.Collections.Generic.List<PowerType>();
                        foreach (var m in GOA.Game.Miracles.All) if (GOA.Game.Miracles.Unlocked(m.power)) open.Add(m.power);
                        if (most >= 3 && w.Apply(PlayerInput.Miracle(open[turn++ % open.Count], at)).ok) { score.Spend(); miracles++; act = real + pause; }
                        else act = real + 1;
                        continue;
                    }
                    Prop toy = null; int reach = 2;
                    foreach (var p in w.Props) if (World.IsToy(p.type) && p.state == 0 && !World.Gathers(p.type)) { int n = w.InReach(p); if (n > reach) { reach = n; toy = p; } }
                    if (toy != null && w.Apply(PlayerInput.Nudge(toy.id, toy.pos)).ok) { pranks++; act = real + pause; }
                    else act = real + 1;
                }
            }
            finally { GOA.Game.Profile.Pretend(null); }
            return sb.ToString();
        }

        /// <summary>
        /// Rounds of Rush by four pretend players: one who knows it all (an act every 2 seconds, always the best one), a good
        /// one (every 3 seconds, mostly the best one), one who just taps around (every 5 seconds, whatever there is) and one who
        /// has to look for everything first (every 9 seconds). Three rounds each. For Rush.Picked and its stars: with a number, in
        /// so many villages at several hours, best first, without the quiet ones; with -1, in the ones that are picked.
        /// </summary>
        static readonly (string name, float breath, float care)[] Players = { ("master", 2, 1), ("good", 3, 0.75f), ("casual", 5, 0.25f), ("slow", 9, 0.25f) };

        static string Rounds(int count)
        {
            const int Tries = 3;
            var found = new List<(GOA.Game.Rush.Village v, int[] points, string line)>();
            void One(GOA.Game.Rush.Village v, bool any)
            {
                var w = GOA.Game.Pretender.Begin(v);
                int toys = 0, reach = 0;
                foreach (var p in w.Props) if (World.IsToy(p.type) && !World.Gathers(p.type)) { int n = w.InReach(p); if (n > 0) toys++; reach += n; }
                if (!any && (toys < 4 || new GOA.Game.Pretender(3, 0.75f).Play(v, out _).Points < 35000)) return;
                string say = $"{SimTime.Format(w.Time)}, toys {toys} reach {reach}";
                var points = new int[Players.Length];
                for (int k = 0; k < Players.Length; k++)
                {
                    float down = 0, longest = 0, pranks = 0, wonders = 0, bought = 0, time = 0, idle = 0; string stars = "", each = "";
                    for (ulong dice = 1; dice <= Tries; dice++)
                    {
                        var who = new GOA.Game.Pretender(Players[k].breath, Players[k].care, dice);
                        var r = who.Play(v, out float seconds);
                        points[k] += r.Points / Tries;
                        down += r.Sheet.toppled; longest += r.Sheet.bestCombo; pranks += who.Pranks; wonders += who.Wonders; bought += r.Bought; time += seconds; idle += who.Idle;
                        stars += r.Stars; each += (dice > 1 ? "/" : "") + r.Points;
                    }
                    say += $" | {Players[k].name} {each} stars {stars} down {down / Tries:0} longest {longest / Tries:0} pranks {pranks / Tries:0.0} wonders {wonders / Tries:0.0} bought {bought / Tries:0.0} seconds {time / Tries:0} idle {idle / Tries:0}";
                }
                lock (found) found.Add((v, points, say));
            }
            var hours = new[] { 11, 12, 12.35, 13.1, 14, 15, 16, 17.1 };
            if (count < 0) foreach (var p in GOA.Game.Rush.Picked) One(p, true);
            else Parallel.For(0, count, new ParallelOptions { MaxDegreeOfParallelism = 3 }, k => { foreach (double h in hours) One(new GOA.Game.Rush.Village(1 + (ulong)k, (int)(h * 60), GOA.Game.Miracles.All[k % 6].power, 1), false); });
            if (count > 0) found.Sort((a, b) => b.points[1] != a.points[1] ? b.points[1].CompareTo(a.points[1]) : a.v.seed.CompareTo(b.v.seed));
            var sb = new StringBuilder("rounds of Rush, best first (seed, minute, miracle, par: points of each player on average):\n");
            foreach (var f in found) sb.AppendLine($"  ({f.v.seed}, {f.v.minute}, {f.v.miracle}, {f.v.par}: {string.Join(", ", f.points)})  {f.line}");
            foreach (var by in new Func<GOA.Game.Rush.Village, string>[] { v => v.miracle.ToString(), v => $"{v.minute / 60.0:0.0} h", v => ((Season)(v.seed % 28 / 7)).ToString(), v => "everything" })
            {
                foreach (var g in found.GroupBy(f => by(f.v))) sb.AppendLine($"  on average, {g.Key} ({g.Count()}): " + string.Join(", ", Enumerable.Range(0, Players.Length).Select(k => $"{Players[k].name} {g.Average(f => f.points[k]):0}")));
            }
            return sb.ToString();
        }

        static string Happened(byte[] world, Action<World> act)
        {
            var w = World.FromSnapshot(world);
            int before = w.Ledger.Count;
            act(w);
            w.AdvanceTo(w.Time + 45 * SimTime.Minute);
            int n = 0, fell = 0;
            for (int i = before; i < w.Ledger.Count; i++)
            {
                var e = w.Ledger.Events[i];
                if (e.roots.Length == 0 || e.IsIntervention || GOA.Game.ScoreKeeper.Worth(e) <= 0) continue;
                n++;
                if (GOA.Game.ScoreKeeper.IsFall(e)) fell++;
            }
            return $"{fell}/{n}";
        }

        static string Line(ulong seed, string scenario, int years, int rules = 1)
        {
            var sb = new StringBuilder($"{scenario} {seed}:");
            var w = new World(seed, ScenarioDef.Get(scenario), rules);
            for (int y = 1; y <= years; y++)
            {
                var sw = Stopwatch.StartNew();
                w.AdvanceTo(World.StartTime + y * SimTime.Year);
                sb.Append($"  y{y} {sw.Elapsed.TotalSeconds:0.00}s pop {w.Population} hash {w.StateHash()}");
            }
            return sb.ToString();
        }
    }
}
