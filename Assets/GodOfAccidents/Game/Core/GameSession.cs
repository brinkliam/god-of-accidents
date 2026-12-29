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
        public Hand Hand;
        public readonly ScoreKeeper Score = new ScoreKeeper();
        public readonly WishBook Wishes = new WishBook();
        public SessionMode Mode { get; private set; } = SessionMode.Menu;
        public readonly List<Timeline> Timelines = new List<Timeline>();
        public int ActiveIndex { get; private set; }
        public Timeline Timeline => Timelines.Count > 0 ? Timelines[ActiveIndex] : null;
        public World World => _replayWorld ?? Timeline?.World;
        public double DisplayTime { get; private set; }
        public int SpeedIndex { get; private set; } = 1;
        public bool AcceptsInput => Mode == SessionMode.Playing && !_modal && !Busy && !(Round != null && Round.TimeUp);
        public bool InReplay => Mode == SessionMode.Replay;
        public ChallengeStatus Challenge { get; private set; } = new ChallengeStatus();
        /// <summary>How many timelines may be opened next to the first one: two by themselves, and one more for each ad.</summary>
        const int Branches = 2;
        public int BranchAllowance { get; private set; } = Branches;
        /// <summary>The player's next act is foreseen before it happens.</summary>
        public bool GlimpseArmed { get; private set; }
        // What an ad has earned is kept with the world it was earned in, and at once.
        public void EarnGlimpse() { GlimpseArmed = true; SaveSoon(); }
        public void EarnTimeline() { BranchAllowance++; SaveSoon(); }
        public int InsightTokens;
        public bool BonusUnlocked;
        public SimEvent ReplayEvent { get; private set; }
        /// <summary>The round against the clock that is being played, or has just ended; null in every other world.</summary>
        public RushRound Round { get; private set; }
        /// <summary>True while a long job (loading, branching, replaying) runs behind the veil: the village stands still.</summary>
        public bool Busy;
        /// <summary>
        /// Runs a long job a slice per frame behind a progress bar (set by the UI). Anything that lives history again
        /// must go through this; the ...Steps methods below change nothing until they have finished.
        /// </summary>
        public Action<string, IEnumerable<Progress>> RunLong = (m, steps) => { foreach (var _ in steps) { } };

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
        /// <summary>The morning paper is out: everything the player did since the last one.</summary>
        public event Action<Gazette.Paper> OnPaper;
        /// <summary>Takes the picture for its front page.</summary>
        public readonly Photographer Photo = new Photographer();
        /// <summary>Takes the camera along when the player sets something off.</summary>
        public readonly ActionCam Director = new ActionCam();
        /// <summary>A saved village is back: how many hours the player was away.</summary>
        public event Action<double> OnWelcomeBack;
        /// <summary>The guided moment of a challenge: the villager the player should act on.</summary>
        public event Action<int> OnGuide;
        /// <summary>A run has bought this many seconds on the clock of a round.</summary>
        public event Action<int> OnSeconds;
        /// <summary>The clock has run out: nothing more can be set off, but what is under way may still arrive.</summary>
        public event Action OnTimeUp;
        /// <summary>The round is over, and this is what it leaves behind.</summary>
        public event Action<Rush.Booked> OnRoundOver;
        /// <summary>Nobody is looking any more: the page or the app has gone into the background.</summary>
        public event Action OnAway;
        float _timeUpAt;
        float _lastDrama = -100;
        int _speedRestore = -1, _slowedTo;
        float _restoreAt, _nextSlowMo, _grantSoon;
        double _nightUntil;

        /// <summary>Slow down to a speed at which something can be followed, then give the player theirs back.</summary>
        void SlowTo(int index, float seconds)
        {
            if (SpeedIndex <= index) return;
            if (_speedRestore < 0) _speedRestore = SpeedIndex;
            SpeedIndex = _slowedTo = index;
            _restoreAt = Time.unscaledTime + seconds;
        }

        void SlowForMoment() => SlowTo(2, 3.5f);

        void Awake()
        {
            Score.OnRank += _ => { if (Round == null) _grantSoon = 99; };     // a new rank fills the well (between two steps of the simulation, see Update)
            Score.OnPoints += (e, p) =>
            {
                if (Round == null) { Today.Add(Today.Count.Points, p); Today.Reach(Today.Count.Combo, Score.Combo); return; }
                int seconds = Round.Reached(Score.Combo);
                if (seconds > 0) OnSeconds?.Invoke(seconds);
            };
            Wishes.OnGranted += w => { Score.Give(w.points); Score.Charge(0.25f); };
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

        /// <summary>Automatic play-throughs keep their saves here instead of in the player's own place.</summary>
        public static string SaveFolder;
        WorldShelf _shelf;
        public WorldShelf Shelf => _shelf ??= new WorldShelf(SaveFolder ?? Application.persistentDataPath);
        string _place = "";        // where on the shelf the world being lived in belongs
        int _saveGeneration;
        public bool HasSave => Shelf.Latest != null;
        public string Place => _place;

        // ------------------------------------------------------------------ lifecycle

        public void StartMenu()
        {
            Mode = SessionMode.Menu;
            ForgetWorld();
            Timelines.Clear();
            TitleMorning();
            Rig.AutoOrbit = true;
            Rig.FocusOn(new Vector3(2, 0, 3), TitleDistance, 0.01f, 205, 36);
        }

        /// <summary>
        /// Every way into another world comes through here first. What is left over from the one before (its first prank, its
        /// wishes, the speed to go back to after a slow moment) can only do harm in the next.
        /// </summary>
        void ForgetWorld()
        {
            Round = null;
            Score.Use(null);
            Director.Stop();
            Wishes.Clear();
            Photo.Clear();
            FirstPrank = -1;
            HoldsBreath = FirstPush = false;
            _replayWorld = null;
            _guideDay = -1;
            _nightUntil = 0;
            _speedRestore = -1;
            _slowMo = _grantSoon = _timeUpAt = 0;
            _saved = default;
        }

        // ------------------------------------------------------------------ the title

        const float TitleDistance = 58;
        float _titleNext;

        void TitleMorning()
        {
            // the first of the picked villages: its first day is known to be a fair one
            _menuWorld = new World(Opening.Picked.Length > 0 ? Opening.Picked[0].seed : 2026, ScenarioDef.Sandbox);
            _menuWorld.AdvanceTo(World.StartTime + 3 * SimTime.Hour);
            DisplayTime = _menuWorld.Time;
            BindView(_menuWorld);
            _titleNext = 2.5f;
        }

        /// <summary>
        /// Behind the title the village has its accidents without anybody's help: every now and then the best prank there is
        /// goes off, and the camera drifts over to it. The day never ends in rain or darkness; it simply begins again.
        /// </summary>
        void TitleMischief(World w, float dt)
        {
            if (SimTime.HourOfDay(w.Time) > 19 || SimTime.DayIndex(w.Time) > 0) { TitleMorning(); return; }
            _titleNext -= dt;
            if (_titleNext > 0) return;
            _titleNext = 2f;
            Prop best = null; int most = 1;
            foreach (var p in w.Props)
            {
                if (!World.IsToy(p.type) || World.Gathers(p.type) || p.state != 0) continue;
                int n = w.InReach(p);
                if (n > most) { most = n; best = p; }
            }
            if (best == null) return;
            w.Apply(PlayerInput.Grant(9));
            if (!w.Apply(PlayerInput.Nudge(best.id, best.pos)).ok) return;
            _titleNext = 11f;
            // it keeps turning while it goes there
            if (!GameSettings.ReduceMotion) Rig.FocusOn(TerrainBuilder.Ground(best.pos), TitleDistance, 5f, Rig.Yaw + 11f, 36);
        }

        World MenuOrActive => Mode == SessionMode.Menu ? _menuWorld : World;

        /// <summary>The toy that is about to bowl somebody over in a village started with <see cref="NewGame"/>(guided), or -1.</summary>
        public int FirstPrank { get; private set; } = -1;

        /// <summary>
        /// A free village begins once people are about, not at dawn with everyone in bed. For somebody's very first game it
        /// begins at a moment when pushing the barrels is sure to go well: the simulation is exact, so it can be tried on a
        /// copy first.
        /// </summary>
        void StartMorning(bool guided)
        {
            var (at, _) = Opening.Find(Timeline.World, guided);
            if (!guided || at < 0) return;
            if (Timeline.World.Time != at)
            {
                // the best moment has gone by: live the same morning again up to it
                Timelines[0] = new Timeline(Timeline.Seed, Timeline.Scenario) { Name = Timeline.Name };
                Timeline.World.AdvanceTo(at);
            }
            FirstPrank = Opening.Barrels(Timeline.World).id;
        }

        // ------------------------------------------------------------------ against the clock

        /// <summary>
        /// A round in the village of the day. The village the player lives in has nothing to do with it: it is put away as it
        /// is before the round begins, and nothing of the round is ever written over it.
        /// </summary>
        public void StartRush()
        {
            Leaving();
            var round = Rush.Round(DateTime.Now, Profile.Data);
            NewGame(ScenarioDef.Rush, round.Village.seed, round: round);
        }

        /// <summary>Everything stands ready, and stands still: the clock starts with the first act.</summary>
        void SetUp(RushRound round)
        {
            var w = Timeline.World;
            w.AdvanceTo(SimTime.StartOfDay(w.Time) + round.Village.minute * SimTime.Minute);
            Round = round;
            Score.Use(round.Sheet);
        }

        void TickRound()
        {
            Round.Tick(DisplayTime, Score.Combo);
            if (Round.TimeUp && _timeUpAt == 0)
            {
                _timeUpAt = Time.unscaledTime;
                Services.Ads.NotifyGameplay();
                OnTimeUp?.Invoke();
            }
            // however quickly the last run is over, there is a moment to take it in
            if (Round.Over && Time.unscaledTime > _timeUpAt + 1.5f) EndRound();
        }

        void EndRound()
        {
            Mode = SessionMode.Results;
            SpeedIndex = 0;
            _slowMo = _timeUpAt = 0;
            Director.Stop();
            var booked = Rush.Book(Profile.Data, Round);
            Profile.Touch();
            // the round's sheet is full; what it is worth goes to the player's own account
            Score.Use(null);
            Score.Give(booked.gained);
            Profile.Save();
            Services.Analytics.Track("rush_end", ("points", Round.Points.ToString()), ("stars", Round.Stars.ToString()), ("run", Round.Sheet.bestCombo.ToString()),
                ("more", Round.MoreTaken ? "1" : "0"), ("rounds", Profile.Data.rushRounds.ToString()));
            OnRoundOver?.Invoke(booked);
        }

        /// <summary>
        /// The same round goes on, with thirty seconds more on the clock, and begins like the first time: all the energy there
        /// is, every toy ready, somebody near them, and the whole village in view.
        /// </summary>
        public void MoreTime()
        {
            if (Round == null || Mode != SessionMode.Results || !Round.Extend()) return;
            Timeline.Act(PlayerInput.Grant(Timeline.Scenario.maxEnergy));
            // nobody sees this part, so nobody hears of it, and it counts for nothing
            bool busy = Busy;
            Busy = true;
            Rush.Gather(Timeline.World);
            Busy = busy;
            DisplayTime = Timeline.World.Time;
            Score.Use(Round.Sheet);
            Mode = SessionMode.Playing;
            SpeedIndex = 0;
            WholeVillage(1.1f);
        }

        void WholeVillage(float seconds) => Rig.FocusOn(new Vector3(10, 0, 0), 85, seconds, 200, 46);

        /// <param name="place">Whose place on the shelf it takes; by itself it finds an empty one (see <see cref="WorldShelf"/>).</param>
        /// <param name="round">For Rush: the round that is played in it (by itself today's).</param>
        public void NewGame(ScenarioDef scenario, ulong seed, bool guided = false, string place = null, RushRound round = null)
        {
            var s = scenario.fixedSeed != 0 ? scenario.fixedSeed : seed;
            _place = place ?? Shelf.PlaceFor(scenario);
            var before = Shelf.At(_place).Read();
            _saveGeneration = before?.generation ?? 0;
            _autosave = SaveEvery;
            ForgetWorld();
            Timelines.Clear();
            Timelines.Add(new Timeline(s, scenario) { Name = "Prime Timeline" });
            ActiveIndex = 0;
            if (scenario.isRush) SetUp(round ?? Rush.Round(DateTime.Now, Profile.Data));
            else if (Timeline.World.Mischief) StartMorning(guided);
            Mode = SessionMode.Playing;
            Challenge = Challenges.Evaluate(Timeline.World);
            DisplayTime = Timeline.World.Time;
            Timeline.Day.Begin(Gazette.DayOf(Timeline.World.Time));
            SpeedIndex = FirstPrank >= 0 || Round != null ? 0 : 1;   // the first prank waits for the player
            // the same world once more still has what an ad has earned there; every other one begins without
            bool again = before != null && before.Is(scenario, s);
            GlimpseArmed = again && before.glimpse;
            BranchAllowance = Math.Max(Branches, again ? before.branches : 0);
            BindView(Timeline.World);
            Rig.AutoOrbit = false;
            WholeVillage(Round != null ? 1.1f : 2.2f);
            Services.Analytics.Track(Round != null ? "rush_start" : "world_start", ("scenario", scenario.id), ("seed", s.ToString()));
            Services.Ads.NotifyGameplay();
            OnWorldChanged?.Invoke();
        }

        void BindView(World w)
        {
            if (_subscribed != null) _subscribed.OnEvent -= HandleEvent;
            _subscribed = w;
            w.OnEvent += HandleEvent;
            Score.Day = Timeline?.Day ?? new DaySheet();
            View.Bind(w);
        }

        /// <param name="pause">A place for a break with an advertisement, if one is due.</param>
        public void ReturnToMenu(bool pause = true)
        {
            Leaving();
            StartMenu();
            if (pause) Services.Ads.TryShowInterstitial(Placements.ReturnToWorldSelect);
            OnWorldChanged?.Invoke();
        }

        // ------------------------------------------------------------------ time

        public void SetSpeed(int idx)
        {
            if (Round != null) return;      // here the clock decides
            SpeedIndex = Mathf.Clamp(idx, 0, Speeds.Length - 1);
            _speedRestore = -1; // the player chose a speed: respect it
            _nightUntil = 0;
            Services.Ads.NotifyGameplay();
        }

        /// <summary>Hurry through the night to when the first people come out. Anything serious on the way ends it.</summary>
        public void SkipNight()
        {
            if (Mode != SessionMode.Playing || Round != null) return;
            double h = SimTime.HourOfDay((long)DisplayTime);
            SetSpeed(1);
            _nightUntil = DisplayTime + (h > 12 ? 24 - h + 7.2 : 7.2 - h) * SimTime.Hour;
        }

        public bool SkippingNight => _nightUntil > 0;

        public void TogglePause() => SetSpeed(SpeedIndex == 0 ? Math.Max(1, _speedBeforeModal) : 0);

        // ------------------------------------------------------------------ the player's own hand

        /// <summary>
        /// The very first throw: what will happen has been tried out beforehand, so the village holds its breath until
        /// something has hit somebody.
        /// </summary>
        public bool HoldsBreath;
        /// <summary>The very first push may be a clumsy one: it finds what it is meant for.</summary>
        public bool FirstPush;

        /// <summary>
        /// What the hand does is told to the village here, without the fanfare of a power: it happens many times a minute, and
        /// the player sees for themself how it went.
        /// </summary>
        public PowerResult Handle(PlayerInput input)
        {
            if (Mode != SessionMode.Playing || Busy || Timeline == null) return PowerResult.Fail("Not now.");
            var r = Timeline.Act(input);
            var step = (HandStep)(int)input.amount;
            if (r.ok && HoldsBreath && (step == HandStep.Person || step == HandStep.Thing)) { HoldsBreath = false; SpeedIndex = 1; View.Wake(); }
            return r;
        }

        /// <summary>The player has got hold of something: whoever paused the village wants to see what happens.</summary>
        public void Took(Prop _) { if (SpeedIndex == 0 && !HoldsBreath) SetSpeed(1); Services.Ads.NotifyGameplay(); }

        /// <summary>As long as something is in the hand or in the air, time goes by at a speed at which one can follow it.</summary>
        public void AtHand()
        {
            _nightUntil = 0;
            SlowTo(1, 1.5f);
            if (_speedRestore >= 0) _restoreAt = Time.unscaledTime + 1.5f;
        }

        /// <summary>How fast loose things move: slower for a moment after a blow, and not at all while the village stands still.</summary>
        public float Slow => SpeedIndex == 0 && !HoldsBreath ? 0 : _slowMo > 0 && !GameSettings.ReduceMotion ? Mathf.Lerp(1f, 0.3f, Mathf.Clamp01(_slowMo / 0.35f)) : 1;

        bool HandBusy => Hand != null && Hand.Busy;
        /// <summary>Whoever has only just let go of something is about to reach for the next thing: the camera stays where it is.</summary>
        bool HandsStill => Hand == null || !Hand.On || Hand.Idle > 2.5f;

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
            if (w == null || Away) return;
            if (Busy)
            {
                // a long job has the simulation: keep drawing the village, unless a page covers it, but leave time alone
                if (Rig.Blind) return;
                View.Tick(DisplayTime, dt, 0, Rig.Cam);
                View.Atmosphere.Tick(w, DisplayTime, dt, GameSettings.Quality == 0);
                return;
            }

            float speed = Mode == SessionMode.Menu ? Speeds[1] : Speeds[SpeedIndex];
            if (Mode == SessionMode.Menu && !_modal) { TitleMischief(w, dt); w = MenuOrActive; }
            if (Mode == SessionMode.Replay) speed = SpeedIndex == 0 ? 0 : 120 * Mathf.Max(1, SpeedIndex);
            if (_nightUntil > 0 && Mode == SessionMode.Playing && SpeedIndex > 0)
            {
                speed = 9000;
                if (DisplayTime >= _nightUntil) { _nightUntil = 0; speed = Speeds[SpeedIndex]; }
            }
            if (Mode == SessionMode.Playing && _slowMo > 0)
            {
                // slow-motion while one of your chain reactions unfolds
                _slowMo -= dt;
                if (!GameSettings.ReduceMotion) speed *= Mathf.Lerp(1f, 0.3f, Mathf.Clamp01(_slowMo / 0.35f));
            }
            DisplayTime += dt * speed;
            Rig.Frozen = Mode != SessionMode.Menu && (speed <= 0 || _modal);
            if (_speedRestore >= 0 && Time.unscaledTime > _restoreAt && _slowMo <= 0 && Score.Combo == 0) { if (SpeedIndex == _slowedTo) SpeedIndex = _speedRestore; _speedRestore = -1; }

            if (Mode == SessionMode.Replay) StepReplay();
            else AdvanceBudgeted(w);

            if (Hand != null) Hand.Tick(dt);
            // (markers are for challenges, where one only nudges; in a free village the things themselves are there to be touched)
            View.ByHand = Hand != null && Hand.On;
            View.ShowOpportunities = Mode == SessionMode.Playing && !_modal && GameSettings.Hints && !View.ByHand;
            View.Tick(DisplayTime, dt, speed, Rig.Cam);
            View.Atmosphere.Tick(w, DisplayTime, dt, GameSettings.Quality == 0);

            if (Mode != SessionMode.Playing || SpeedIndex > 2 || _nightUntil > 0) Director.Stop();
            else if (speed > 0) Director.Tick(w, Rig, DisplayTime, dt, Frame.Height > Frame.Width);

            if (Mode == SessionMode.Playing && Round != null)
            {
                if (speed > 0) { Score.Tick(dt); TickRound(); }
                Profile.Tick();
            }
            else if (Mode == SessionMode.Playing)
            {
                _challengeCheck -= dt;
                if (_challengeCheck <= 0)
                {
                    _challengeCheck = Timeline.Scenario.isChallenge ? 0.4f : 1f;
                    Challenge = Challenges.Evaluate(Timeline.World);
                    if (Timeline.Scenario.isChallenge && !Timeline.ResultSeen && (Challenge.state == ChallengeState.Won || Challenge.state == ChallengeState.Failed)) ResolveChallenge();
                }
                GuideMoment();
                Morning();
                Photo.Tick(Rig.Cam);
                if (_grantSoon > 0) { if (!Timeline.Scenario.isChallenge) Timeline.Act(PlayerInput.Grant(_grantSoon)); _grantSoon = 0; }
                if (speed > 0) { Score.Tick(dt); Wishes.Tick(Timeline.World, Score, dt); }
                Profile.Tick();
                _autosave -= dt;
                // not in the middle of the fun, where even a blink would show, unless the fun goes on and on
                if (_autosave <= 0 && (Calm || _autosave < -25)) { if (Now == _saved) _autosave = SaveEvery; else Save(); }
            }
        }

        /// <summary>
        /// Every morning the paper comes out. Only for days that were lived at a speed at which they could be seen: nobody
        /// wants a hundred papers after a hundred years.
        /// </summary>
        void Morning()
        {
            var w = Timeline.World;
            var sheet = Timeline.Day;
            long day = Gazette.DayOf(w.Time);
            if (day == sheet.day) return;
            bool next = day == sheet.day + 1 && w.Mischief && SpeedIndex <= 2 && FirstDayOver(w);
            int points = sheet.points, longest = sheet.combo;
            sheet.Begin(day);
            var d = Profile.Data;
            if (next)
            {
                long to = SimTime.StartOfDay(w.Time) + Gazette.Hour;
                var p = Gazette.Write(w, to - SimTime.Day, to);
                p.points = points; p.longest = longest;
                p.stars = Gazette.Stars(p.points, Profile.Rank);
                p.bonus = Gazette.Bonus(p.stars);
                p.waited = _nightUntil > 0;
                p.best = d.papers > 0 && p.points > d.bestDay;
                if (p.points > d.bestDay) d.bestDay = p.points;
                if (!p.Quiet) d.papers++;
                Photo.Turn();
                Score.Give(p.bonus);
                Today.Reach(Today.Count.Stars, p.stars);
                Services.Analytics.Track("paper", ("stars", p.stars.ToString()), ("points", p.points.ToString()));
                _nightUntil = 0;
                OnPaper?.Invoke(p);
                SaveSoon();
            }
            else Photo.Clear();
            Profile.Touch();
        }

        /// <summary>Nothing can be in the paper about a village that has only just begun.</summary>
        static bool FirstDayOver(World w) => w.Time > World.StartTime + 6 * SimTime.Hour;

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
                w.AdvanceTo(Math.Min(target, w.Time + 2 * SimTime.Hour));
                if (_simClock.Elapsed.TotalMilliseconds > budgetMs && w.Time < target) { DisplayTime = w.Time; break; }
            }
            // moments to come back to are kept according to how much work it took to get here
            if (Mode == SessionMode.Playing && Round == null && Timeline != null && w == Timeline.World) Timeline.Worked(_simClock.Elapsed.TotalSeconds);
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
        public IEnumerable<Progress> SkipSteps(int maxYears = 5)
        {
            if (Timeline == null || !Timeline.Scenario.isChallenge || Mode != SessionMode.Playing) yield break;
            var w = Timeline.World;
            int Done(ChallengeStatus c) { int n = 0; foreach (var st in c.steps) if (st.done) n++; return n; }
            int before = Done(Challenges.Evaluate(w));
            long from = w.Time, end = w.Time + maxYears * SimTime.Year, look = from;
            try
            {
                while (w.Time < end)
                {
                    _simClock.Restart();
                    w.AdvanceTo(Math.Min(end, w.Time + 2 * SimTime.Hour));
                    Timeline.Worked(_simClock.Elapsed.TotalSeconds);
                    DisplayTime = w.Time; // the seasons go by behind the veil
                    if (w.Time >= look)
                    {
                        look = w.Time + 2 * SimTime.Day;
                        var c = Challenges.Evaluate(w);
                        if (c.state != ChallengeState.InProgress || Done(c) > before) break;
                    }
                    yield return new Progress((w.Time - from) / (float)(end - from), w.Time);
                }
            }
            finally
            {
                // also when the player stops it early: they are simply somewhere along the way
                DisplayTime = w.Time;
                SpeedIndex = 0;
                Challenge = Challenges.Evaluate(w);
                OnWorldChanged?.Invoke();
                Toast("Time folds forward to " + SimTime.Format(w.Time) + ".");
            }
        }

        void ResolveChallenge()
        {
            Mode = SessionMode.Results;
            SpeedIndex = 0;
            Timeline.ResultSeen = true;
            Services.Analytics.Track(Challenge.state == ChallengeState.Won ? "challenge_won" : "challenge_failed",
                ("scenario", Timeline.Scenario.id), ("interventions", Timeline.World.InterventionCount.ToString()), ("year", SimTime.Year1(Timeline.World.Time).ToString()));
            if (Challenge.state == ChallengeState.Won) PlayerPrefs.SetInt("goa_stars_" + Timeline.Scenario.id, Mathf.Max(PlayerPrefs.GetInt("goa_stars_" + Timeline.Scenario.id, 0), Challenge.stars));
            Save();
            OnChallengeResolved?.Invoke(Challenge);
        }

        /// <summary>After the results card: stay and look around in the world the challenge was played in.</summary>
        public void ContinueAfterResults()
        {
            SpeedIndex = 1;
            Services.Ads.TryShowInterstitial(Placements.AfterChallengeResults);     // while these are still the results (IsCriticalMoment)
            Mode = SessionMode.Playing;
        }

        /// <summary>A timeline made from the one on the screen: as long as it is still the same day there, that day goes on.</summary>
        void GoOnWithDay(Timeline t)
        {
            t.Day.Begin(Gazette.DayOf(t.World.Time));
            if (t.Day.day == Timeline.Day.day) t.Day.Copy(Timeline.Day);
        }

        public IEnumerable<Progress> SecondChanceSteps()
        {
            Timeline rewound = null;
            foreach (var p in Timeline.BranchSteps(Timeline.LastInterventionTime(), Timeline.Name, t => rewound = t)) yield return p;
            rewound.Modernise();
            GoOnWithDay(rewound);
            ForgetWorld();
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
            if (GlimpseArmed && Round == null && input.kind == InputKind.Power)
            {
                var pre = Timeline.World.Validate(input);
                if (!pre.ok) { Toast(pre.message); return pre; }
                GlimpseArmed = false;
                input.amount = 0;       // what is foreseen goes its own way, with no finger that leads it; and if they want it, it happens just so
                RunLong("Glimpsing two years ahead", GlimpseSteps(input, at));
                return new PowerResult { ok = true, message = "glimpse", eventId = -1 };    // (nothing has happened yet: no wind takes anything along)
            }
            return ActNow(input);
        }

        IEnumerable<Progress> GlimpseSteps(PlayerInput input, Vector3 at)
        {
            Counterfactual.Glimpse g = null;
            bool shown = false;
            try
            {
                foreach (var p in Counterfactual.ForeseeSteps(Timeline, input, 2 * SimTime.Year, x => g = x)) yield return p;
                shown = true;
                SetModal(true);
                OnGlimpse?.Invoke(g, input, at);
            }
            finally { if (!shown || !g.valid) GlimpseArmed = true; } // stopped early, or there was nothing to see: the glimpse they earned is still theirs
        }

        public PowerResult ActNow(PlayerInput input)
        {
            bool miracle = input.kind == InputKind.Power && World.IsMiracle(input.power);
            if (miracle && !Score.Charged) { var no = PowerResult.Fail("Cause a little more trouble first: the miracle bar is not full."); Toast(no.message); OnActed?.Invoke(no, input); return no; }
            var r = Timeline.Act(input);
            if (!r.ok) Toast(r.message);
            else
            {
                Services.Analytics.Track("power_used", ("power", input.power.ToString()), ("year", SimTime.Year1(Timeline.World.Time).ToString()));
                if (Round != null) { Round.Acted(DisplayTime); SpeedIndex = 1; }
                if (miracle) { Score.Spend(); if (Round == null) Today.Add(Today.Count.Miracle); }
                // a prank would be over before it was seen when the days are rushing by
                var toy = input.power == PowerType.Nudge ? Timeline.World.GetProp(input.targetId) : null;
                bool prank = toy != null && World.IsToy(toy.type);
                if (miracle || prank) SlowTo(1, 9f);
                if (prank) { var (at, hold, leash) = ActionCam.For(toy); Director.Begin(Rig, at, hold, leash); }
                else if (miracle && input.amount <= 0) Director.Begin(Rig, TerrainBuilder.Ground(new Vec2(input.x, input.z)), ActionCam.HoldFor(input.power), ActionCam.LeashFor(input.power), 6f);
                if (input.power == PowerType.Tremor) Rig.Shake(2.6f, 1.3f);
                else Rig.Shake(input.power == PowerType.Gust || miracle ? 0.9f : 0.4f, 0.3f);
                Services.Ads.NotifyGameplay();
            }
            OnActed?.Invoke(r, input);
            return r;
        }

        public void GrantEnergy(float amount, bool quiet = false)
        {
            if (Timeline == null) return;
            Timeline.Act(PlayerInput.Grant(amount));
            if (!quiet) Toast($"+{amount:0} divine energy");
        }

        // ------------------------------------------------------------------ events

        void HandleEvent(SimEvent e)
        {
            if (Busy)
            {
                // years going by behind the veil: discoveries still count, but no fanfare for every little thing
                var found = Mode == SessionMode.Playing ? Codex.Consider(e) : null;
                if (found.HasValue) OnCodex?.Invoke(found.Value);
                return;
            }
            OnEvent?.Invoke(e);
            if (View) View.OnSimEvent(e);
            if (Mode == SessionMode.Playing && (e.type == SimEventType.FireStarted || e.type == SimEventType.BuildingDestroyed || e.type == SimEventType.CartRoll) && e.hasPos && Vector3.Distance(Rig.Target, TerrainBuilder.Ground(e.pos)) < 90) Rig.Shake(1.1f, 0.5f);
            if (Mode != SessionMode.Playing && Mode != SessionMode.Replay) return;
            var cx = Codex.Consider(e);
            if (cx.HasValue) Services.Analytics.Track("codex_unlock", ("entry", cx.Value.id));
            if (Round != null) { RoundEvent(e, cx); return; }
            if (cx.HasValue) { OnCodex?.Invoke(cx.Value); Score.Give(50); }
            if (Mode == SessionMode.Playing)
            {
                bool watching = SpeedIndex <= 2 && _nightUntil <= 0;
                Score.Event(World, e, watching);
                if (watching && e.roots.Length > 0) Photo.Consider(World, e, Rig);
                if (watching && e.roots.Length > 0 && e.causes.Length > 0) Director.Event(e);
                Today.Event(World, e);
                Wishes.Event(World, e);
                if (_nightUntil > 0 && e.magnitude >= 3) _nightUntil = 0;
            }
            bool chained = e.roots.Length > 0;
            if (chained && e.causes.Length > 0 && Mode == SessionMode.Playing)
            {
                // the first blow of a prank lands in slow motion; after that the fun is in keeping up
                if (e.magnitude >= 2 && SpeedIndex <= 2 && Time.unscaledTime > _nextSlowMo) { _slowMo = 0.6f; _nextSlowMo = Time.unscaledTime + 6f; }
                Rig.Shake(e.magnitude >= 2 ? 0.2f + 0.14f * e.magnitude : 0.1f, 0.25f);
                // only big moments, at least two links from your act (an ordinary Distract never triggers the bars)
                // (a strike or a miracle happens where the player is already looking: no need to grab the camera)
                bool dramatic = e.depth >= 2 && e.type != SimEventType.Strike && e.type != SimEventType.Miracle && (e.magnitude >= 3 || DramaticTypes.Contains(e.type));
                if (dramatic && e.hasPos && GameSettings.Cinematics && !Director.On && !HandBusy && Time.unscaledTime - _lastDrama > 20f && !Rig.UserMovedRecently && HandsStill)
                {
                    // the dramatic moment: a low swoop onto the consequence, in slow motion
                    _lastDrama = _lastCinematic = Time.unscaledTime;
                    SlowForMoment();
                    // (somebody who plays with their own hands and sees it anyway doesn't want the village pulled from under them)
                    var at = TerrainBuilder.Ground(e.pos);
                    if (Hand != null && Hand.On && Rig.Sees(at)) _slowMo = 1.4f;
                    else
                    {
                        _slowMo = 2.6f;
                        var (yaw, pitch) = Rig.Clearest(at, 28, Rig.Yaw + 35f, 32f);   // from the side, but never onto a roof
                        Rig.FocusOn(at, 28, GameSettings.ReduceMotion ? 0.01f : 1.3f, yaw, pitch);
                        OnDrama?.Invoke(e);
                    }
                }
                OnChainLink?.Invoke(e);
            }
            bool big = e.magnitude >= 4 || (e.turningPoint && chained);
            if (big && Mode == SessionMode.Playing)
            {
                OnTurningPoint?.Invoke(e);
                if (GameSettings.Cinematics && !Director.On && !HandBusy && Time.unscaledTime - _lastCinematic > 6 && e.hasPos && !Rig.UserMovedRecently && HandsStill
                    && !(Hand != null && Hand.On && Rig.Sees(TerrainBuilder.Ground(e.pos))))
                {
                    _lastCinematic = Time.unscaledTime;
                    SlowForMoment();
                    Rig.FocusOn(TerrainBuilder.Ground(e.pos), 34, GameSettings.ReduceMotion ? 0.01f : 1.8f);
                }
            }
        }

        /// <summary>
        /// In a round only the score, the shaking and the first blow count. No drama, no news, no wishes, no tasks: there is
        /// no time for them, and the camera belongs to the player.
        /// </summary>
        void RoundEvent(SimEvent e, Codex.Entry? found)
        {
            if (found.HasValue) Round.Finds.Add(found.Value.title);     // the page at the end tells of it
            if (Mode != SessionMode.Playing || Round.Over) return;
            Score.Event(World, e, true);
            if (e.roots.Length == 0 || e.causes.Length == 0) return;
            Director.Event(e);
            if (e.magnitude >= 2 && Time.unscaledTime > _nextSlowMo) { _slowMo = 0.6f; _nextSlowMo = Time.unscaledTime + 6f; }
            Rig.Shake(e.magnitude >= 2 ? 0.2f + 0.14f * e.magnitude : 0.1f, 0.25f);
        }

        public void Toast(string msg) => OnToast?.Invoke(msg);

        /// <summary>True while ads must not interrupt: a chain reaction or cinematic is unfolding, a replay, or a power gesture.</summary>
        public bool IsCriticalMoment(PowerController pc)
        {
            if (Mode == SessionMode.Replay) return true;
            // Breaks by themselves: the chain has ended, or has been left. (What led to a victory was always "recent", so that
            // these two moments, the best there are, used to be closed.)
            if (Mode == SessionMode.Menu || Mode == SessionMode.Results) return false;
            if (Round != null || HandBusy || pc != null && pc.Captured) return true;
            if (Time.unscaledTime - _lastCinematic < 8 || Score.Combo > 0) return true;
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

        public IEnumerable<Progress> BranchSteps(long at)
        {
            if (!CanBranch) { Toast("You have no timelines left. The web of history can open another."); yield break; }
            Timeline nb = null;
            foreach (var p in Timeline.BranchSteps(at, NumeralName(Timelines.Count + 1), t => nb = t)) yield return p;
            nb.Modernise();
            GoOnWithDay(nb);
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
            ForgetWorld();
            ActiveIndex = idx;
            DisplayTime = Timeline.World.Time;
            BindView(Timeline.World);
            Challenge = Challenges.Evaluate(Timeline.World);
            OnWorldChanged?.Invoke();
        }

        public IEnumerable<Progress> ReplaySteps(SimEvent e)
        {
            if (Timeline == null || e == null) yield break;
            long start = Math.Max(World.StartTime, e.time - 25 * SimTime.Minute);
            var again = Timeline.Again(Timeline.InputsBefore(start), start);
            while (!again.Done) { again.Step(); yield return again.Progress; }
            _replayPending.Clear();
            foreach (var i in Timeline.Inputs) if (i.time >= start) _replayPending.Add(i);
            _replayWorld = again.World;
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

        /// <summary>The longest that play goes on without being kept. The paper, the pause menu and leaving keep it at once.</summary>
        const float SaveEvery = 20;

        bool Calm => Score.Combo == 0 && _slowMo <= 0 && !Director.On && !HandBusy;
        /// <summary>What there would be to save: nothing new while time stands still and nobody acts or earns anything.</summary>
        (string, int, int, long, int, bool, int) Now => (_place, ActiveIndex, Timelines.Count, Timeline.World.Time, Timeline.Inputs.Count, GlimpseArmed, BranchAllowance);
        (string, int, int, long, int, bool, int) _saved;

        public void SaveSoon() => _autosave = Mathf.Min(_autosave, 0.3f);

        /// <summary>There is a world here that somebody will come back to (nobody comes back to the middle of a round).</summary>
        bool Keeping => Timelines.Count > 0 && WorldShelf.Keeps(Timeline.Scenario);

        /// <summary>The page or the app is being left, perhaps for good: keep everything, now.</summary>
        public void Leaving()
        {
            if (Mode == SessionMode.Playing && !Busy && Hand != null) Hand.Settle();
            // Only what is new: a page forgotten in another tab must not write over what has been played since.
            if (Mode == SessionMode.Menu || !Keeping || Now == _saved) Profile.Save(); else Save();
        }

        /// <summary>Nobody is looking (the page is hidden behind another one): the village waits, and is silent.</summary>
        public bool Away
        {
            get => _away;
            set { if (_away == value) return; _away = value; if (value) Left(); PageBridge.Sound(!value); }
        }
        bool _away;

        void Left() { Leaving(); OnAway?.Invoke(); }

        public void Save()
        {
            Profile.Save();
            if (!Keeping || Busy) return;
            try
            {
                var f = new SaveFile
                {
                    active = ActiveIndex, savedAtUtc = DateTime.UtcNow.ToString("o"), people = Timeline.World.Population,
                    over = Timeline.Scenario.isChallenge && Challenge.state == ChallengeState.Failed,
                    glimpse = GlimpseArmed, branches = BranchAllowance
                };
                var worlds = new List<byte[]>();
                foreach (var t in Timelines) { f.timelines.Add(t.ToSave()); worlds.Add(t.Now().Data); }
                Shelf.At(_place).Write(f, worlds, _saveGeneration);
                _saveGeneration = f.generation;
                _saved = Now;
                _autosave = SaveEvery;
                Shelf.Changed();
                Services.Analytics.Flush();
            }
            catch (Exception ex) { Debug.LogWarning("[GOA] save failed: " + ex.Message); Toast("Could not save: " + ex.Message); }
        }

        /// <summary>
        /// Bring back the saved game. Normally a moment's work (each world is on disk); a save from an older version has
        /// to live its history again once, which is then saved the quick way.
        /// </summary>
        /// <param name="place">Which one (see <see cref="WorldShelf"/>); by itself the village lived in last.</param>
        public IEnumerable<Progress> LoadSteps(string place = null)
        {
            place ??= Shelf.Latest?.place ?? "";
            var store = Shelf.At(place);
            var f = store.Read();
            if (f == null) { Toast("The saved history could not be read."); yield break; }
            var loaded = new List<Timeline>();
            bool same = true;
            int n = f.timelines.Count;
            for (int k = 0; k < n; k++)
            {
                Timeline t = null;
                foreach (var p in Timeline.FromSaveSteps(f.timelines[k], store.ReadWorld(f.timelines[k].worldFile), x => t = x))
                    yield return new Progress((k + p.part) / n, p.time);
                if (!t.VerifyHash(f.timelines[k])) same = false;
                loaded.Add(t);
            }
            // nothing changes until everything is back, so stopping early or a damaged file leaves the menu as it was
            Timelines.Clear();
            Timelines.AddRange(loaded);
            _place = place;
            foreach (var t in Timelines)
            {
                t.Modernise();   // toys and miracles come to villages from before they existed
                t.ResultSeen = t.Scenario.isChallenge && Challenges.Evaluate(t.World).state == ChallengeState.Won;
                if (t.Day.day != DaySheet.Unknown) continue;
                t.Day.Begin(Gazette.DayOf(t.World.Time));       // (a save from before the day was kept with its world)
                if (place == Shelf.Latest?.place && t == Timelines[Mathf.Clamp(f.active, 0, Timelines.Count - 1)]) Profile.TakeDay(t.Day);
            }
            ForgetWorld();
            _saveGeneration = f.generation;
            _autosave = 0; // write it back the quick way at once
            ActiveIndex = Mathf.Clamp(f.active, 0, Timelines.Count - 1);
            GlimpseArmed = f.glimpse;
            BranchAllowance = Math.Max(Math.Max(Branches, f.branches), Timelines.Count - 1);
            Mode = SessionMode.Playing;
            DisplayTime = Timeline.World.Time;
            SpeedIndex = 1;   // back to a living village, not a frozen one
            BindView(Timeline.World);
            Challenge = Challenges.Evaluate(Timeline.World);
            Rig.AutoOrbit = false;
            Rig.FocusOn(new Vector3(10, 0, 0), 85, 1.5f);
            if (!same) Toast("This save was made by a different version, so a few details of its history may differ.");
            Services.Analytics.Track("world_load");
            OnWorldChanged?.Invoke();
            double away = DateTime.TryParse(f.savedAtUtc, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out var saved)
                ? Math.Max(0, (DateTime.UtcNow - saved.ToUniversalTime()).TotalHours) : 0;
            OnWelcomeBack?.Invoke(away);
        }

        void OnApplicationPause(bool paused) { if (paused) Left(); }
        void OnApplicationQuit() { Leaving(); Services?.Shutdown(); }
    }
}
