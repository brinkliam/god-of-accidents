using System;
using System.Collections.Generic;
using System.IO;
using GOA.Services;
using GOA.Sim;
using UnityEngine;

namespace GOA.Game
{
    public enum SessionMode { Menu, Playing, Replay, Results }

    /// <summary>
    /// Owns the timelines and the flow of simulated time, and is the only place player inputs reach the simulation.
    /// The view and UI read from it; ads, analytics and saves hang off it.
    /// </summary>
    public sealed class GameSession : MonoBehaviour
    {
        public static readonly float[] Speeds = { 0, 120, 600, 3600, 43200, 172800 };
        public static readonly string[] SpeedNames = { "Paused", "Living", "Brisk", "Days", "Seasons", "Ages" };

        public WorldView View;
        public CameraRig Rig;
        public ServicesHub Services;
        public SessionMode Mode { get; private set; } = SessionMode.Menu;
        public readonly List<Timeline> Timelines = new List<Timeline>();
        public int ActiveIndex { get; private set; }
        public Timeline Timeline => Timelines.Count > 0 ? Timelines[ActiveIndex] : null;
        public World World => _replayWorld ?? Timeline?.World;
        public double DisplayTime { get; private set; }
        public int SpeedIndex { get; private set; } = 1;
        public bool AcceptsInput => Mode == SessionMode.Playing && !_modal;
        public bool InReplay => Mode == SessionMode.Replay;
        public ChallengeStatus Challenge { get; private set; } = new ChallengeStatus();
        public int BranchAllowance = 2;
        public bool GlimpseArmed;
        public int InsightTokens;
        public bool BonusUnlocked;
        public SimEvent ReplayEvent { get; private set; }
        /// <summary>Runs work that re-simulates history behind a short overlay (set by the UI).</summary>
        public Action<string, Action> RunHeavy = (m, a) => a();

        public event Action<SimEvent> OnEvent;
        public event Action<SimEvent> OnTurningPoint;
        public event Action<string> OnToast;
        public event Action<Codex.Entry> OnCodex;
        public event Action OnWorldChanged;
        public event Action<ChallengeStatus> OnChallengeResolved;
        public event Action<Counterfactual.Glimpse, PlayerInput, Vector3> OnGlimpse;
        public event Action<PowerResult, PlayerInput> OnActed;
        /// <summary>A new link in a chain the player started (it has player roots and a cause).</summary>
        public event Action<SimEvent> OnChainLink;

        /// <summary>Events the world makes on its own that are worth a toast and a camera ping.</summary>
        public static bool IsNews(SimEvent e) => e.roots.Length == 0 && e.magnitude >= 2 && e.hasPos && (e.type == SimEventType.TownEvent || e.type == SimEventType.Arrival || e.type == SimEventType.Marriage
            || e.type == SimEventType.Birth || e.type == SimEventType.Death || e.type == SimEventType.FireStarted || e.type == SimEventType.Brawl || e.type == SimEventType.Theft
            || e.type == SimEventType.Sabotage || e.type == SimEventType.Feud || e.type == SimEventType.Rescue || e.type == SimEventType.Heroism || e.type == SimEventType.Construction);
        /// <summary>A big consequence of the player's chain: the camera swoops in (letterbox, slow motion).</summary>
        public event Action<SimEvent> OnDrama;
        /// <summary>The guided moment of a challenge: the villager the player should act on.</summary>
        public event Action<int> OnGuide;
        float _lastDrama = -100;
        int _speedRestore = -1;
        float _restoreAt;

        /// <summary>Drop to Brisk for a cinematic, then give the player their speed back a few seconds later.</summary>
        void SlowForMoment()
        {
            if (SpeedIndex <= 2) return;
            if (_speedRestore < 0) _speedRestore = SpeedIndex;
            SpeedIndex = 2;
            _restoreAt = Time.unscaledTime + 3.5f;
        }
        static readonly HashSet<SimEventType> DramaticTypes = new HashSet<SimEventType>
        {
            SimEventType.Heroism, SimEventType.Rescue, SimEventType.FireStarted, SimEventType.FireSpread, SimEventType.BuildingDestroyed,
            SimEventType.WellBroken, SimEventType.CartRoll, SimEventType.Marriage, // physical drama; meetings and courtships are not
        };
        float _slowMo;
        long _guideDay = -1;

        World _menuWorld;
        World _replayWorld;
        readonly List<PlayerInput> _replayPending = new List<PlayerInput>();
        double _replayEnd;
        float _lastCinematic = -100;
        float _challengeCheck;
        float _autosave;
        bool _modal;
        int _speedBeforeModal = 1;
        World _subscribed;

        string SavePath => Path.Combine(Application.persistentDataPath, "goa_save.json");
        public bool HasSave => File.Exists(SavePath);

        // ------------------------------------------------------------------ lifecycle

        public void StartMenu()
        {
            Mode = SessionMode.Menu;
            _menuWorld = new World(2026, ScenarioDef.Sandbox);
            _menuWorld.AdvanceTo(World.StartTime + 3 * SimTime.Hour);
            Timelines.Clear();
            _replayWorld = null;
            DisplayTime = _menuWorld.Time;
            BindView(_menuWorld);
            Rig.AutoOrbit = true;
            Rig.FocusOn(new Vector3(6, 0, 0), 120, 0.01f, 210, 40);
        }

        World MenuOrActive => Mode == SessionMode.Menu ? _menuWorld : World;

        public void NewGame(ScenarioDef scenario, ulong seed)
        {
            var s = scenario.fixedSeed != 0 ? scenario.fixedSeed : seed;
            Timelines.Clear();
            Timelines.Add(new Timeline(s, scenario) { Name = "Prime Timeline" });
            ActiveIndex = 0;
            _replayWorld = null;
            _guideDay = -1;
            Mode = SessionMode.Playing;
            Challenge = Challenges.Evaluate(Timeline.World);
            DisplayTime = Timeline.World.Time;
            SpeedIndex = 1;
            BranchAllowance = 2;
            BindView(Timeline.World);
            Rig.AutoOrbit = false;
            Rig.FocusOn(new Vector3(10, 0, 0), 85, 2.2f, 200, 46);
            Services.Analytics.Track("world_start", ("scenario", scenario.id), ("seed", s.ToString()));
            Services.Ads.NotifyGameplay();
            OnWorldChanged?.Invoke();
        }

        void BindView(World w)
        {
            if (_subscribed != null) _subscribed.OnEvent -= HandleEvent;
            _subscribed = w;
            w.OnEvent += HandleEvent;
            View.Bind(w);
        }

        public void ReturnToMenu()
        {
            if (Mode == SessionMode.Playing || Mode == SessionMode.Results) Save();
            Services.Ads.TryShowInterstitial(Placements.ReturnToWorldSelect);
            StartMenu();
            OnWorldChanged?.Invoke();
        }

        // ------------------------------------------------------------------ time

        public void SetSpeed(int idx)
        {
            SpeedIndex = Mathf.Clamp(idx, 0, Speeds.Length - 1);
            _speedRestore = -1; // the player chose a speed: respect it
            Services.Ads.NotifyGameplay();
        }

        public void TogglePause() => SetSpeed(SpeedIndex == 0 ? Math.Max(1, _speedBeforeModal) : 0);

        public void SetModal(bool on)
        {
            if (on == _modal) return;
            _modal = on;
            if (on) { _speedBeforeModal = SpeedIndex; SpeedIndex = 0; }
            else SpeedIndex = Math.Max(_speedBeforeModal, Mode == SessionMode.Menu ? 1 : _speedBeforeModal);
        }

        void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            var w = MenuOrActive;
            if (w == null) return;

            float speed = Mode == SessionMode.Menu ? 240 : Speeds[SpeedIndex];
            if (Mode == SessionMode.Replay) speed = SpeedIndex == 0 ? 0 : 120 * Mathf.Max(1, SpeedIndex);
            if (Mode == SessionMode.Playing && _slowMo > 0)
            {
                // slow-motion while one of your chain reactions unfolds
                _slowMo -= dt;
                if (!GameSettings.ReduceMotion) speed *= Mathf.Lerp(1f, 0.3f, Mathf.Clamp01(_slowMo / 0.35f));
            }
            DisplayTime += dt * speed;
            Rig.Frozen = Mode != SessionMode.Menu && (speed <= 0 || _modal);
            if (_speedRestore >= 0 && Time.unscaledTime > _restoreAt && _slowMo <= 0) { if (SpeedIndex == 2) SpeedIndex = _speedRestore; _speedRestore = -1; }

            if (Mode == SessionMode.Replay) StepReplay();
            else AdvanceBudgeted(w);

            View.ShowOpportunities = Mode == SessionMode.Playing && !_modal && GameSettings.Hints;
            View.Tick(DisplayTime, dt, speed, Rig.Cam);
            View.Atmosphere.Tick(w, DisplayTime, dt, GameSettings.Quality == 0);

            if (Mode == SessionMode.Playing)
            {
                _challengeCheck -= dt;
                if (_challengeCheck <= 0)
                {
                    _challengeCheck = Timeline.Scenario.isChallenge ? 0.4f : 1f;
                    Challenge = Challenges.Evaluate(Timeline.World);
                    if (Timeline.Scenario.isChallenge && (Challenge.state == ChallengeState.Won || Challenge.state == ChallengeState.Failed)) ResolveChallenge();
                }
                GuideMoment();
                _autosave -= dt;
                if (_autosave <= 0) { _autosave = 60; Save(); }
            }
        }

        readonly System.Diagnostics.Stopwatch _simClock = new System.Diagnostics.Stopwatch();

        /// <summary>
        /// Advance the world toward the displayed time in slices, stopping when this frame's budget is spent.
        /// At the top speeds a busy stretch of history then slows time for a moment instead of freezing the frame.
        /// </summary>
        void AdvanceBudgeted(World w)
        {
            long target = (long)DisplayTime;
            if (target <= w.Time) { w.AdvanceTo(target); return; }
            float budgetMs = Application.platform == RuntimePlatform.WebGLPlayer ? 9f : 12f;
            _simClock.Restart();
            while (w.Time < target)
            {
                w.AdvanceTo(Math.Min(target, w.Time + 6 * SimTime.Hour));
                if (_simClock.Elapsed.TotalMilliseconds > budgetMs && w.Time < target) { DisplayTime = w.Time; break; }
            }
        }

        /// <summary>
        /// Forgotten Genius: the first time the key moment arrives (Ambrose passing Wren), slow time, fly the camera
        /// there and say what to do. Once per world.
        /// </summary>
        void GuideMoment()
        {
            // once per afternoon until the player has acted, so speeding past it is never fatal
            if (Timeline == null || Timeline.Scenario.id != "forgotten_genius" || Timeline.World.InterventionCount > 0) return;
            long day = SimTime.DayIndex(Timeline.World.Time);
            if (day == _guideDay) return;
            foreach (var o in View.Opportunities)
            {
                if (o.heat < 1.1f) continue;
                _guideDay = day;
                // pause on the moment and keep him in frame, so the player can act calmly
                SpeedIndex = 0;
                int target = o.targetId;
                Rig.FocusOn(TerrainBuilder.Ground(o.pos), 30, GameSettings.ReduceMotion ? 0.01f : 1.4f);
                Rig.Follow = () => View.PositionOf(PickKind.Citizen, target, DisplayTime);
                OnGuide?.Invoke(target);
                Toast("Now! " + o.hint + ". Time is paused: choose Distract and tap him.");
                break;
            }
        }

        /// <summary>
        /// Challenges: run history forward (at most maxYears) until the next goal is reached or the challenge resolves.
        /// For the long stretches (a sparked child growing up) that would otherwise take many minutes at top speed.
        /// </summary>
        public string SkipToNextMilestone(int maxYears = 5)
        {
            if (Timeline == null || !Timeline.Scenario.isChallenge || Mode != SessionMode.Playing) return "";
            var w = Timeline.World;
            int Done() { int n = 0; foreach (var st in Challenges.Evaluate(w).steps) if (st.done) n++; return n; }
            int before = Done();
            long end = w.Time + maxYears * SimTime.Year;
            while (w.Time < end)
            {
                w.AdvanceTo(Math.Min(end, w.Time + 10 * SimTime.Day));
                var c = Challenges.Evaluate(w);
                if (c.state != ChallengeState.InProgress || Done() > before) break;
            }
            DisplayTime = w.Time;
            SpeedIndex = 0;
            Challenge = Challenges.Evaluate(w);
            OnWorldChanged?.Invoke();
            return $"{SimTime.Format(w.Time)}";
        }

        void ResolveChallenge()
        {
            Mode = SessionMode.Results;
            SpeedIndex = 0;
            Services.Analytics.Track(Challenge.state == ChallengeState.Won ? "challenge_won" : "challenge_failed",
                ("scenario", Timeline.Scenario.id), ("interventions", Timeline.World.InterventionCount.ToString()), ("year", SimTime.Year1(Timeline.World.Time).ToString()));
            if (Challenge.state == ChallengeState.Won) PlayerPrefs.SetInt("goa_stars_" + Timeline.Scenario.id, Mathf.Max(PlayerPrefs.GetInt("goa_stars_" + Timeline.Scenario.id, 0), Challenge.stars));
            Save();
            OnChallengeResolved?.Invoke(Challenge);
        }

        /// <summary>After the results card: keep playing in this world as a sandbox.</summary>
        public void ContinueAfterResults()
        {
            Mode = SessionMode.Playing;
            SpeedIndex = 1;
            Services.Ads.TryShowInterstitial(Placements.AfterChallengeResults);
        }

        public void SecondChance()
        {
            var rewound = Timeline.RewindLastIntervention();
            Timelines[ActiveIndex] = rewound;
            DisplayTime = rewound.World.Time;
            Mode = SessionMode.Playing;
            SpeedIndex = 0;
            BindView(rewound.World);
            Challenge = Challenges.Evaluate(rewound.World);
            Toast("Time folds back to the moment before your last intervention.");
            OnWorldChanged?.Invoke();
        }

        public void Retry()
        {
            var sc = Timeline.Scenario; var seed = Timeline.Seed;
            NewGame(sc, seed);
        }

        // ------------------------------------------------------------------ powers

        public PowerResult Act(PlayerInput input, Vector3 at)
        {
            if (!AcceptsInput) return PowerResult.Fail("Not now.");
            if (GlimpseArmed && input.kind == InputKind.Power)
            {
                var pre = Timeline.World.Validate(input);
                if (!pre.ok) { Toast(pre.message); return pre; }
                GlimpseArmed = false;
                RunHeavy("Glimpsing two years ahead...", () =>
                {
                    var g = Counterfactual.Foresee(Timeline, input, 2 * SimTime.Year);
                    SetModal(true);
                    OnGlimpse?.Invoke(g, input, at);
                });
                return new PowerResult { ok = true, message = "glimpse" };
            }
            return ActNow(input);
        }

        public PowerResult ActNow(PlayerInput input)
        {
            var r = Timeline.Act(input);
            if (!r.ok) Toast(r.message);
            else
            {
                Services.Analytics.Track("power_used", ("power", input.power.ToString()), ("year", SimTime.Year1(Timeline.World.Time).ToString()));
                Rig.Shake(input.power == PowerType.Gust ? 0.9f : 0.5f, 0.3f);
                Services.Ads.NotifyGameplay();
            }
            OnActed?.Invoke(r, input);
            return r;
        }

        public void GrantEnergy(float amount)
        {
            if (Timeline == null) return;
            Timeline.Act(PlayerInput.Grant(amount));
            Toast($"+{amount:0} divine energy");
        }

        // ------------------------------------------------------------------ events

        void HandleEvent(SimEvent e)
        {
            OnEvent?.Invoke(e);
            if (View) View.OnSimEvent(e);
            if (Mode == SessionMode.Playing && (e.type == SimEventType.FireStarted || e.type == SimEventType.BuildingDestroyed || e.type == SimEventType.CartRoll) && e.hasPos && Vector3.Distance(Rig.Target, TerrainBuilder.Ground(e.pos)) < 90) Rig.Shake(1.1f, 0.5f);
            if (Mode != SessionMode.Playing && Mode != SessionMode.Replay) return;
            var cx = Codex.Consider(e);
            if (cx.HasValue) { OnCodex?.Invoke(cx.Value); Services.Analytics.Track("codex_unlock", ("entry", cx.Value.id)); }
            bool chained = e.roots.Length > 0;
            if (chained && e.causes.Length > 0 && Mode == SessionMode.Playing)
            {
                if (e.magnitude >= 2 && SpeedIndex <= 2) _slowMo = 1.3f;
                Rig.Shake(0.25f + 0.2f * e.magnitude, 0.3f);
                // only big moments, at least two links from your act (an ordinary Distract never triggers the bars)
                bool dramatic = e.depth >= 2 && (e.magnitude >= 3 || DramaticTypes.Contains(e.type));
                if (dramatic && e.hasPos && GameSettings.Cinematics && Time.unscaledTime - _lastDrama > 12f)
                {
                    // the dramatic moment: a low swoop onto the consequence, in slow motion
                    _lastDrama = _lastCinematic = Time.unscaledTime;
                    SlowForMoment();
                    _slowMo = 2.6f;
                    Rig.FocusOn(TerrainBuilder.Ground(e.pos), 26, GameSettings.ReduceMotion ? 0.01f : 1.3f, Rig.Yaw + 35f, 30f);
                    OnDrama?.Invoke(e);
                }
                OnChainLink?.Invoke(e);
            }
            bool big = e.magnitude >= 4 || (e.turningPoint && chained);
            if (big && Mode == SessionMode.Playing)
            {
                OnTurningPoint?.Invoke(e);
                if (GameSettings.Cinematics && Time.unscaledTime - _lastCinematic > 6 && e.hasPos && !Rig.UserMovedRecently)
                {
                    _lastCinematic = Time.unscaledTime;
                    SlowForMoment();
                    Rig.FocusOn(TerrainBuilder.Ground(e.pos), 34, GameSettings.ReduceMotion ? 0.01f : 1.8f);
                }
            }
        }

        public void Toast(string msg) => OnToast?.Invoke(msg);

        /// <summary>True while ads must not interrupt: a chain reaction or cinematic is unfolding, a replay, or a power gesture.</summary>
        public bool IsCriticalMoment(PowerController pc)
        {
            if (Mode == SessionMode.Replay) return true;
            if (pc != null && pc.Captured) return true;
            if (Time.unscaledTime - _lastCinematic < 8) return true;
            var w = World;
            if (w == null) return false;
            foreach (var f in w.Fires) if (f.active) return true;
            if (w.Cart != null && !w.Cart.done) return true;
            foreach (var b in w.Birds) if (!b.landed) return true;
            int recent = 0;
            for (int i = w.Ledger.Count - 1; i >= 0 && i > w.Ledger.Count - 30; i--)
            {
                var e = w.Ledger.Events[i];
                if (w.Time - e.time > 2 * SimTime.Hour) break;
                if (e.roots.Length > 0) recent++;
            }
            return recent > 0;
        }

        // ------------------------------------------------------------------ timelines, replay

        public bool CanBranch => Timelines.Count < BranchAllowance + 1;

        public void Branch(long at)
        {
            if (!CanBranch) { Toast("No more alternate timelines available. A Timeline Experiment can open another."); return; }
            var nb = Timeline.Branch(at, NumeralName(Timelines.Count + 1));
            Timelines.Add(nb);
            SwitchTimeline(Timelines.Count - 1);
            SpeedIndex = 0;
            Services.Analytics.Track("timeline_branch");
            Toast($"{nb.Name} begins at {SimTime.Format(at)}. Change what happens next.");
        }

        static string NumeralName(int n)
        {
            string[] r = { "", "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X" };
            return "Timeline " + (n < r.Length ? r[n] : n.ToString());
        }

        public void SwitchTimeline(int idx)
        {
            if (idx < 0 || idx >= Timelines.Count) return;
            ExitReplay(false);
            ActiveIndex = idx;
            DisplayTime = Timeline.World.Time;
            BindView(Timeline.World);
            Challenge = Challenges.Evaluate(Timeline.World);
            OnWorldChanged?.Invoke();
        }

        public void EnterReplay(SimEvent e)
        {
            if (Timeline == null || e == null) return;
            long start = Math.Max(World.StartTime, e.time - 25 * SimTime.Minute);
            var kept = new List<PlayerInput>();
            _replayPending.Clear();
            foreach (var i in Timeline.Inputs) { if (i.time < start) kept.Add(i); else _replayPending.Add(i); }
            _replayWorld = Timeline.Replay(Timeline.Seed, Timeline.Scenario, kept, start);
            _replayEnd = Math.Min(Timeline.World.Time, e.time + 3 * SimTime.Hour);
            ReplayEvent = e;
            Mode = SessionMode.Replay;
            DisplayTime = start;
            SpeedIndex = 1;
            BindView(_replayWorld);
            if (e.hasPos) Rig.FocusOn(TerrainBuilder.Ground(e.pos), 26, 1.2f);
            Services.Analytics.Track("replay_start", ("event", e.type.ToString()));
            OnWorldChanged?.Invoke();
        }

        void StepReplay()
        {
            long target = (long)Math.Min(DisplayTime, _replayEnd);
            while (_replayPending.Count > 0 && _replayPending[0].time <= target)
            {
                var i = _replayPending[0];
                _replayPending.RemoveAt(0);
                _replayWorld.AdvanceTo(i.time);
                _replayWorld.Apply(i);
            }
            _replayWorld.AdvanceTo(target);
            if (DisplayTime >= _replayEnd) { DisplayTime = _replayEnd; SpeedIndex = 0; }
        }

        public void ExitReplay(bool notify = true)
        {
            if (Mode != SessionMode.Replay) return;
            _replayWorld = null;
            ReplayEvent = null;
            Mode = SessionMode.Playing;
            DisplayTime = Timeline.World.Time;
            SpeedIndex = 0;
            BindView(Timeline.World);
            if (notify) OnWorldChanged?.Invoke();
        }

        // ------------------------------------------------------------------ save / load

        public void Save()
        {
            if (Timelines.Count == 0) return;
            try
            {
                var f = new SaveFile { active = ActiveIndex, savedAtUtc = DateTime.UtcNow.ToString("o") };
                foreach (var t in Timelines) f.timelines.Add(t.ToSave());
                File.WriteAllText(SavePath, JsonUtility.ToJson(f));
                Services.Analytics.Flush();
            }
            catch (Exception ex) { Debug.LogWarning("[GOA] save failed: " + ex.Message); Toast("Could not save: " + ex.Message); }
        }

        public bool Load()
        {
            try
            {
                if (!HasSave) return false;
                var f = JsonUtility.FromJson<SaveFile>(File.ReadAllText(SavePath));
                if (f == null || f.timelines == null || f.timelines.Count == 0) return false;
                Timelines.Clear();
                bool allValid = true;
                foreach (var ts in f.timelines)
                {
                    var t = Timeline.FromSave(ts);
                    if (!t.VerifyHash(ts)) allValid = false;
                    Timelines.Add(t);
                }
                ActiveIndex = Mathf.Clamp(f.active, 0, Timelines.Count - 1);
                BranchAllowance = Math.Max(2, Timelines.Count - 1);
                Mode = SessionMode.Playing;
                _replayWorld = null;
                DisplayTime = Timeline.World.Time;
                SpeedIndex = 0;
                BindView(Timeline.World);
                Challenge = Challenges.Evaluate(Timeline.World);
                Rig.AutoOrbit = false;
                Rig.FocusOn(new Vector3(10, 0, 0), 85, 1.5f);
                if (!allValid) Toast("This save was made by a different version; history was re-simulated and may differ slightly.");
                Services.Analytics.Track("world_load");
                OnWorldChanged?.Invoke();
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[GOA] load failed: " + ex);
                Toast("The saved history could not be read.");
                return false;
            }
        }

        void OnApplicationPause(bool paused) { if (paused && Mode == SessionMode.Playing) Save(); }
        void OnApplicationQuit() { if (Mode == SessionMode.Playing) Save(); Services?.Shutdown(); }
    }
}
