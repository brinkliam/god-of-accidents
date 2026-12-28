using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GOA.Sim;
using UnityEngine;

namespace GOA.Game
{
    /// <summary>
    /// Scripted visual check for player builds. Launch with <c>-goaShowcase</c>: it plays the round-2 moments by itself
    /// (the Forgotten Genius guided moment, distracting Ambrose near Wren, the lantern fire at night, a midday overview),
    /// saves a screenshot of each to the persistent data path with a log of what happened, and quits.
    /// Does nothing without the flag.
    /// </summary>
    public class Showcase : MonoBehaviour
    {
        public static void MaybeStart(GameObject host)
        {
            if (System.Environment.GetCommandLineArgs().Contains("-goaShowcase")) host.AddComponent<Showcase>();
        }

        readonly List<string> _log = new List<string>();
        Bootstrap B => Bootstrap.Instance;

        void Note(string s) { _log.Add($"{Time.realtimeSinceStartup,7:0.0}s  {s}"); Debug.Log("[GOA showcase] " + s); }

        IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(Application.persistentDataPath, "showcase_" + name + ".png"));
            Note("screenshot " + name + " at " + SimTime.Format(B.Session.World.Time));
            yield return null;
        }

        IEnumerator Start()
        {
            PlayerPrefs.DeleteKey("goa_codex"); // fresh codex so the reveal shows
            yield return new WaitForSeconds(2);
            var s = B.Session;
            int codex = 0, drama = 0, guide = -1;
            s.OnCodex += e => { codex++; Note("codex: " + e.title); };
            s.OnDrama += e => { drama++; Note("drama: " + e.title); };
            s.OnGuide += id => { guide = id; Note("guide on " + s.World.GetCitizen(id).Name); };
            s.OnEvent += e => { if (e.roots.Length > 0 && e.magnitude >= 2) Note("chain: " + e.title); };

            // 1. Forgotten Genius: the guided moment
            Note(DevTools.Start("forgotten_genius"));
            yield return null;
            Note(DevTools.Skip(8.0));
            DevTools.Speed(2);
            float until = Time.realtimeSinceStartup + 240; // up to two afternoons at Brisk speed
            while (guide < 0 && Time.realtimeSinceStartup < until) yield return null;
            yield return new WaitForSeconds(1.8f);
            yield return Shot("1_guide");

            // 2. act on it: Distract the tinkerer while Wren is near
            if (guide >= 0)
            {
                var r = s.ActNow(GOA.Sim.PlayerInput.DistractCitizen(guide));
                Note("distract: " + (r.ok ? r.message : "refused " + r.message));
                DevTools.Speed(1);
                yield return new WaitForSeconds(1.0f);
                yield return Shot("2_after_distract");
                until = Time.realtimeSinceStartup + 40;
                while (drama == 0 && codex < 2 && Time.realtimeSinceStartup < until) yield return null;
                yield return new WaitForSeconds(0.9f);
                yield return Shot("3_moment");
                yield return new WaitForSeconds(1.6f);
                yield return Shot("4_moment_later");
                // the late goals: skip ahead twice
                for (int k = 0; k < 3 && s.Challenge.state == ChallengeState.InProgress; k++)
                {
                    foreach (var _ in s.SkipSteps()) { }
                    Note("skip ahead -> " + GOA.Sim.SimTime.Format(s.World.Time));
                    yield return new WaitForSeconds(1.5f);
                }
                Note("challenge: " + s.Challenge.state + " " + s.Challenge.headline);
                yield return new WaitForSeconds(2.5f);
                yield return Shot("4b_after_skips");
            }
            else Note("guide never fired");

            // 3. the lantern fire at night in a sandbox
            Note(DevTools.Start("sandbox", 2026));
            yield return null;
            Note(DevTools.Skip(14.5));
            DevTools.Speed(1);
            yield return new WaitForSeconds(1.5f);
            Note(DevTools.NudgeLantern());
            yield return new WaitForSeconds(4f);
            yield return Shot("5_lantern");
            until = Time.realtimeSinceStartup + 30;
            int before = drama;
            while (drama == before && Time.realtimeSinceStartup < until) yield return null;
            yield return new WaitForSeconds(1.2f);
            yield return Shot("6_fire");

            // 4. midday overview
            Note(DevTools.Start("sandbox", 2026));
            yield return null;
            Note(DevTools.Skip(6.2));
            DevTools.Speed(0);
            DevTools.Cam(0, -8, 90, 30, 42);
            yield return new WaitForSeconds(3f);
            yield return Shot("7_noon");

            // 5. the Web of History
            typeof(UIRoot).GetMethod("OpenTimeline", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.Invoke(B.UI, null);
            yield return new WaitForSeconds(1.5f);
            yield return Shot("8_timeline");
            typeof(UIRoot).GetMethod("CloseTimeline", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.Invoke(B.UI, null);

            // 6. the living village: day one versus day four, same camera
            Note(DevTools.Start("sandbox", 2026));
            yield return null;
            Note(DevTools.Skip(6.0));
            DevTools.Speed(0);
            DevTools.Cam(2, -4, 105, 30, 50);
            yield return new WaitForSeconds(3f);
            yield return Shot("9_day1_noon");
            Note($"day 1: population {s.World.Population}, buildings {s.World.Buildings.Count(b => b.Complete)}, sites {s.World.Buildings.Count(b => !b.Complete && !b.destroyed)}");
            Note(DevTools.Skip(72.0));
            DevTools.Speed(0);
            DevTools.Cam(2, -4, 105, 30, 50);
            yield return new WaitForSeconds(4f);
            yield return Shot("10_day4_noon");
            Note($"day 4: population {s.World.Population}, buildings {s.World.Buildings.Count(b => b.Complete)}, sites {s.World.Buildings.Count(b => !b.Complete && !b.destroyed)}");

            // 6b. the farming year: harvest home at the barn, then winter ploughing
            Note(DevTools.Skip(221.5));   // summer, day 6, 17:30: sheaves coming in
            DevTools.Speed(1);
            DevTools.Cam(-18, -48, 62, 20, 48);
            yield return new WaitForSeconds(4f);
            yield return Shot("12_harvest_fields");
            DevTools.Cam(-21, -29, 24, 35, 40);
            yield return new WaitForSeconds(3f);
            yield return Shot("13_harvest_barn");
            Note($"harvest: {SimTime.Format(s.World.Time)}, days of food {s.World.DaysOfFood:0.0}");
            Note(FindAnyObjectByType<WorldView>()?.CropDebug(s.World.Time) ?? "no world view");
            Note(DevTools.Skip(232.0));   // winter, day 2, mid-morning ploughing
            DevTools.Speed(1);
            DevTools.Cam(-12, -66, 60, 15, 50);
            yield return new WaitForSeconds(4f);
            yield return Shot("14_winter_ploughing");
            DevTools.Cam(-30, -52, 22, 25, 38);
            yield return new WaitForSeconds(3f);
            yield return Shot("15_winter_plough_close");
            Note($"winter: {SimTime.Format(s.World.Time)}");

            // 7. optional: five real minutes at Living speed with no input, counting what the world does on its own
            if (System.Environment.GetCommandLineArgs().Contains("-goaCount"))
            {
                Note(DevTools.Start("sandbox", 777));
                yield return null;
                DevTools.Speed(1);
                int news = 0, chron = 0;
                System.Action<SimEvent> count = e => { if (e.roots.Length == 0 && e.magnitude >= 2) { chron++; if (GameSession.IsNews(e)) news++; } };
                s.OnEvent += count;
                float end = Time.realtimeSinceStartup + 300f;
                while (Time.realtimeSinceStartup < end) yield return null;
                s.OnEvent -= count;
                Note($"five real minutes, no input: {chron} Chronicle events ({news} shown as news), game clock {SimTime.Format(s.World.Time)}");
                yield return Shot("11_after_5min");
            }

            Note($"done: codex reveals {codex}, dramatic moments {drama}");
            File.WriteAllLines(Path.Combine(Application.persistentDataPath, "goa_showcase.txt"), _log);
            yield return new WaitForSeconds(1);
            Application.Quit();
        }
    }
}
