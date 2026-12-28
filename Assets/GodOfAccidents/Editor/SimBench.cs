using System;
using System.Diagnostics;
using System.IO;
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
            File.WriteAllText(path, sb.ToString());
            UnityEngine.Debug.Log("[GOA] benchmark\n" + sb);
        }

        /// <summary>How long saving and restoring a world takes, how big it is, and whether it really carries on the same.</summary>
        static string SnapshotLine(ulong seed, string scenario)
        {
            var w = new World(seed, ScenarioDef.Get(scenario));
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

        static string Line(ulong seed, string scenario, int years)
        {
            var sb = new StringBuilder($"{scenario} {seed}:");
            var w = new World(seed, ScenarioDef.Get(scenario));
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
