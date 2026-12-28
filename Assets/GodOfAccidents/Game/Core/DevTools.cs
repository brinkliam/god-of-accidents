using GOA.Sim;
using UnityEngine;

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
            var w = B.Session.World;
            return $"{B.Session.Mode} {SimTime.Format(w.Time)} pop={w.Population} era={w.Era} events={w.Ledger.Count} weather={w.Weather} fps={1f / Mathf.Max(0.0001f, Time.smoothDeltaTime):0}";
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
                "miracle" => Work((PowerType)System.Enum.Parse(typeof(PowerType), a[1], true), F(2), F(3)),
                "charge" => Charge(),
                "points" => Points(int.Parse(a[1])),
                "crowd" => B.View.CrowdDebug(),
                "startup" => Bootstrap.Startup,
                "newday" => NewDay(),
                "overnight" => Overnight(),
                "guide" => Guide(a.Length > 1 ? ulong.Parse(a[1]) : 2026),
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
