using System;
using System.Globalization;
using System.Text;
using GOA.Sim;
using UnityEngine;
using UnityEngine.UIElements;

namespace GOA.Game
{
    /// <summary>Developer hooks for automated verification (screenshots, scripted play-throughs). Not shown to players.</summary>
    public static class DevTools
    {
        static Bootstrap B => Bootstrap.Instance;

        public static string CloseModals()
        {
            GameSettings.ConsentAsked = true;
            B.Services.Ads.Initialize();
            GameSettings.TutorialDone = true;
            var m = typeof(UIRoot).GetMethod("CloseAllModals", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            m?.Invoke(B.UI, null);
            return "ok";
        }

        public static string Start(string scenario, ulong seed = 0)
        {
            CloseModals();
            B.Session.NewGame(ScenarioDef.Get(scenario), seed == 0 ? 1207 : seed);
            return $"started {scenario} at {SimTime.Format(B.Session.World.Time)}";
        }

        public static string Cam(float x, float z, float distance, float yaw, float pitch)
        {
            var r = B.Rig;
            r.AutoOrbit = false;
            r.Follow = null;
            r.FocusOn(new Vector3(x, 0, z), distance, 0.01f, yaw, pitch);
            return "cam";
        }

        public static string Speed(int idx) { B.Session.SetSpeed(idx); return GameSession.SpeedNames[idx]; }

        /// <summary>Jump the displayed time forward (the simulation catches up next frame).</summary>
        public static string Skip(double hours)
        {
            var s = B.Session;
            var f = typeof(GameSession).GetProperty("DisplayTime");
            f.SetValue(s, s.DisplayTime + hours * SimTime.Hour);
            s.World.AdvanceTo((long)s.DisplayTime);
            return SimTime.Format(s.World.Time);
        }

        public static string SetWeather(string w)
        {
            B.Session.World.Weather = (Weather)System.Enum.Parse(typeof(Weather), w);
            return w;
        }

        public static string Screen() => UnityEngine.Screen.width + "x" + UnityEngine.Screen.height;

        public static string State()
        {
            var s = B.Session; var w = s.World;
            if (s.Timeline == null) return $"{s.Mode}, and no village is open";
            string day = $" today={s.Timeline.Day.points} run={s.Timeline.Day.combo} timelines={s.Timelines.Count}/{s.BranchAllowance + 1}{(s.GlimpseArmed ? " glimpse" : "")}";
            return $"{s.Mode} {SimTime.Format(w.Time)} pop={w.Population} era={w.Era} events={w.Ledger.Count} weather={w.Weather}{day} fps={1f / Mathf.Max(0.0001f, Time.smoothDeltaTime):0}";
        }

        /// <summary>Nudge the tavern lantern (for testing the fire, the dramatic moment and the codex reveal).</summary>
        public static string NudgeLantern()
        {
            var w = B.Session.World;
            foreach (var p in w.Props)
                if (p.type == PropType.Lantern)
                {
                    Cam(p.pos.x, p.pos.z, 40, 210, 38);
                    var r = B.Session.Act(GOA.Sim.PlayerInput.Nudge(p.id, p.pos), TerrainBuilder.Ground(p.pos));
                    return r.ok ? "nudged: " + r.message : "refused: " + r.message;
                }
            return "no lantern";
        }

        /// <summary>Push a toy and look at it: "toy Barrels".</summary>
        static string Toy(string name)
        {
            var w = B.Session.World;
            foreach (var p in w.Props)
                if (World.IsToy(p.type) && p.type.ToString().ToLowerInvariant() == name.ToLowerInvariant())
                {
                    int n = w.InReach(p);
                    Cam(p.pos.x, p.pos.z, 34, 200, 38);
                    var r = B.Session.ActNow(GOA.Sim.PlayerInput.Nudge(p.id, p.pos));
                    return $"{p.type} with {n} in reach: {(r.ok ? "ok" : r.message)}";
                }
            return "no such toy";
        }

        static string Reach()
        {
            var w = B.Session.World;
            var sb = new System.Text.StringBuilder(SimTime.Format(w.Time));
            foreach (var p in w.Props) if (World.IsToy(p.type)) sb.Append($" {p.type}={(p.state == 0 ? w.InReach(p).ToString() : "resting")}");
            return sb.ToString();
        }

        static string Work(PowerType power, float x, float z)
        {
            B.Session.Score.Charge(1);
            Cam(x, z, 46, 200, 42);
            var r = B.Session.ActNow(GOA.Sim.PlayerInput.Miracle(power, new Vec2(x, z)));
            return r.ok ? "worked: " + power : r.message;
        }

        /// <summary>Keep everything now, and how long that took.</summary>
        static string SaveNow()
        {
            var c = System.Diagnostics.Stopwatch.StartNew();
            B.Session.Save();
            return $"saved in {c.Elapsed.TotalMilliseconds:0.0} ms";
        }

        /// <summary>What is on the shelf of saved worlds.</summary>
        static string Worlds()
        {
            var sb = new System.Text.StringBuilder(B.Session.Shelf.All.Count + " kept");
            foreach (var k in B.Session.Shelf.All) sb.Append($" [{(k.place.Length == 0 ? "village1" : k.place)}: {k.scenario.id} {SimTime.Format(k.time)} people={k.people}{(k.over ? " over" : "")}]");
            return sb.ToString();
        }

        /// <summary>As if the guided first minute had been played.</summary>
        static string Learned() { CloseModals(); Profile.Data.guided = true; Profile.Touch(); return "knows how to play"; }
        static string Title() { CloseModals(); B.Session.ReturnToMenu(false); return "title"; }

        /// <summary>What a finger could take hold of, and who is about: where on the screen, in parts of its width and its height from the top left.</summary>
        static string Seen()
        {
            var s = B.Session; var w = s.World; var cam = B.Rig.Cam;
            var sb = new StringBuilder(s.Hand.Describe());
            void Spot(string what, Vector3 at)
            {
                var p = cam.WorldToViewportPoint(at);
                if (p.z > 0 && p.x > 0 && p.x < 1 && p.y > 0 && p.y < 1) sb.Append(FormattableString.Invariant($"|{what} {p.x:0.000} {1 - p.y:0.000} ({at.x:0.0} {at.z:0.0})"));
            }
            foreach (var p in w.Props)
            {
                if (!w.CanLift(p)) continue;
                var at = TerrainBuilder.Ground(p.type == PropType.Cart ? w.CartPosition(s.DisplayTime) : p.pos) + Vector3.up * (p.type == PropType.Lantern ? 2.35f : 0.4f);
                if (World.IsToy(p.type) && p.type != PropType.ChapelBell && B.View.Toy(p.id) is ToyView toy) at = toy.Place(toy.Next(0)).at;
                Spot(p.type.ToString(), at);
            }
            foreach (var v in B.View.InSight) Spot((v.Down ? "down:" : "person:") + v.citizenId, v.transform.position + Vector3.up * 0.8f);
            return sb.ToString();
        }

        static string Charge() { B.Session.Score.Charge(1); return "charged"; }
        static string Points(int n) { B.Session.Score.Give(n); return $"{Profile.Data.points} points, {Profile.Title(Profile.Rank)}"; }
        /// <summary>As if the game had been left open since some other day.</summary>
        static string Overnight() { Profile.Data.day = "2000-01-01"; return "good morning"; }
        static string NewDay() { Profile.Data.day = ""; Today.Roll(); Profile.Touch(); return "day " + Profile.Data.daysPlayed; }
        static string Quality(int q) { GameSettings.Quality = q; Bootstrap.ApplyQuality(); return "quality " + q; }

        /// <summary>Play the guided first minute again.</summary>
        static string Guide(ulong seed)
        {
            CloseModals();
            Profile.Data.guided = false;
            B.Session.NewGame(ScenarioDef.Sandbox, seed, true);
            return "first prank: " + B.Session.FirstPrank + " at " + SimTime.Format(B.Session.World.Time);
        }

        /// <summary>
        /// A round against the clock: "rush" the one of today, "rush 5" the sixth of the picked villages, "rush 159 740 FrogRain"
        /// any other.
        /// </summary>
        static string StartRound(string[] a)
        {
            CloseModals();
            var s = B.Session;
            var c = System.Diagnostics.Stopwatch.StartNew();
            if (a.Length < 2) s.StartRush();
            else
            {
                var v = a.Length > 3 ? new Rush.Village(ulong.Parse(a[1]), int.Parse(a[2]), (PowerType)Enum.Parse(typeof(PowerType), a[3], true), 50000) : Rush.Picked[int.Parse(a[1]) % Rush.Picked.Length];
                string today = Rush.Name(DateTime.Now);
                s.Leaving();
                s.NewGame(ScenarioDef.Rush, v.seed, round: new RushRound(v, today, Rush.BestOf(Profile.Data, today), Profile.Data.rushBest));
            }
            return $"ready after {c.ElapsedMilliseconds} ms: " + Round();
        }

        static string Round()
        {
            var s = B.Session; var r = s.Round;
            if (r == null) return "no round";
            var p = Profile.Data;
            return FormattableString.Invariant($"{s.Mode} seed {r.Village.seed} {SimTime.Format(s.World.Time)} {r.Village.miracle} par {r.Village.par}: {(r.Waiting ? "waiting" : r.Over ? "over" : r.TimeUp ? "time up" : "running")} {r.Left(s.DisplayTime):0.0} s left, {r.Points} points, {r.Stars} stars, run {s.Score.Combo}, longest {r.Sheet.bestCombo}, bar {s.Score.Bar:0.00}, energy {s.World.Energy:0.0}, bought {r.Bought}, for the rank {r.Gained}; today {p.rushToday}, ever {p.rushBest}, rank points today {p.rushRank}, rounds {p.rushRounds}; the village has {p.points} points, day {p.dayPoints}");
        }

        /// <summary>Has the rounds against the clock while it is there (see <see cref="Pretender"/>).</summary>
        sealed class PretendPlayer : MonoBehaviour
        {
            public Pretender who;
            void Update()
            {
                var s = B.Session;
                if (s.Round == null || !s.AcceptsInput) return;
                var act = who.Think(s.World, s.Score.Charged, s.Round.Village.miracle, Time.deltaTime);
                if (act != null) s.ActNow(act);
            }
        }

        /// <summary>"pretend 3 0.75": somebody acts every three seconds and mostly takes the best there is. "pretend": nobody does.</summary>
        static string Pretend(string[] a)
        {
            foreach (var old in B.GetComponents<PretendPlayer>()) UnityEngine.Object.Destroy(old);
            if (a.Length < 2) return "hands off";
            B.gameObject.AddComponent<PretendPlayer>().who = new Pretender(float.Parse(a[1], CultureInfo.InvariantCulture), a.Length > 2 ? float.Parse(a[2], CultureInfo.InvariantCulture) : 1, a.Length > 3 ? ulong.Parse(a[3]) : 7);
            return "somebody plays";
        }

        /// <summary>
        /// Where a finger would have to go: every button with these words, or everything of a class (".badge", or only inside of
        /// another one: ".modal-head .btn"): its middle, its size, its words. In parts of the width and the height of the screen.
        /// </summary>
        static string Where(string what)
        {
            var root = B.UI.GetComponent<UIDocument>().rootVisualElement;
            var all = root.worldBound;
            var sb = new StringBuilder();
            var classes = what.StartsWith(".") ? what.Replace(".", "").Split(' ') : null;
            bool Within(VisualElement v, string c) { while ((v = v.parent) != null) if (v.ClassListContains(c)) return true; return false; }
            bool Seen(VisualElement v)
            {
                for (; v != null; v = v.parent) if (v.resolvedStyle.display == DisplayStyle.None || v.resolvedStyle.opacity < 0.05f || v.resolvedStyle.visibility == Visibility.Hidden) return false;
                return true;
            }
            root.Query<VisualElement>().ForEach(v =>
            {
                bool hit = classes != null ? v.ClassListContains(classes[classes.Length - 1]) && (classes.Length == 1 || Within(v, classes[0])) : v is Button b && b.text.IndexOf(what, StringComparison.OrdinalIgnoreCase) >= 0;
                if (!hit || !Seen(v)) return;
                var r = v.worldBound;
                string words = (v as TextElement ?? v.Q<Label>())?.text ?? "", kind = string.Join(" ", v.GetClasses());
                sb.Append(FormattableString.Invariant($"{(r.center.x - all.x) / all.width:0.0000} {(r.center.y - all.y) / all.height:0.0000} {r.width / all.width:0.0000} {r.height / all.height:0.0000} {words} [{kind}]|"));
            });
            return sb.Length > 0 ? sb.ToString() : "nothing";
        }

        /// <summary>
        /// Text commands for scripted browser play-throughs, sent from the page with
        /// unityInstance.SendMessage("GOA", "Dev", "skip 9"). Only active when the page URL contains dev=1.
        /// </summary>
        public static bool On => Application.isEditor || (Application.absoluteURL != null && Application.absoluteURL.Contains("dev=1"));

        public static string Run(string cmd)
        {
            if (!On) return "dev commands are off";
            var a = cmd.Split(' ');
            float F(int i) => float.Parse(a[i], System.Globalization.CultureInfo.InvariantCulture);
            string r = a[0] switch
            {
                "start" => Start(a[1], a.Length > 2 ? ulong.Parse(a[2]) : 0),
                "skip" => Skip(F(1)),
                "speed" => Speed(int.Parse(a[1])),
                "cam" => Cam(F(1), F(2), F(3), F(4), F(5)),
                "lantern" => NudgeLantern(),
                "weather" => SetWeather(a[1]),
                "toy" => Toy(a[1]),
                "reach" => Reach(),
                "seen" => Seen(),
                "miracle" => Work((PowerType)System.Enum.Parse(typeof(PowerType), a[1], true), F(2), F(3)),
                "charge" => Charge(),
                "points" => Points(int.Parse(a[1])),
                "crowd" => B.View.CrowdDebug(),
                "startup" => Bootstrap.Startup,
                "newday" => NewDay(),
                "overnight" => Overnight(),
                "guide" => Guide(a.Length > 1 ? ulong.Parse(a[1]) : 2026),
                "learned" => Learned(),
                "title" => Title(),
                "close" => CloseModals(),
                "rush" => StartRound(a),
                "round" => Round(),
                "pretend" => Pretend(a),
                "where" => Where(cmd.Substring(6)),
                "quality" => Quality(int.Parse(a[1])),
                "save" => SaveNow(),
                "worlds" => Worlds(),
                _ => State(),
            };
            Debug.Log("[GOA dev] " + cmd + " -> " + r);
            return r;
        }
    }
}
