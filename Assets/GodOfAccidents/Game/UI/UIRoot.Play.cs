using System;
using System.Collections.Generic;
using System.Globalization;
using GOA.Services;
using GOA.Sim;
using UnityEngine;
using UnityEngine.UIElements;

namespace GOA.Game
{
    /// <summary>A ring that fills up.</summary>
    public sealed class Gauge : VisualElement
    {
        float _value = -1;
        public Color Full = new Color(0.98f, 0.77f, 0.36f), Empty = new Color(1, 1, 1, 0.14f);

        public float Value
        {
            set
            {
                value = Mathf.Clamp01(value);
                if (Mathf.Abs(value - _value) < 0.004f) return;
                _value = value;
                MarkDirtyRepaint();
            }
        }

        public Gauge()
        {
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;
            style.left = 0; style.top = 0; style.right = 0; style.bottom = 0;
            generateVisualContent += Draw;
        }

        void Draw(MeshGenerationContext ctx)
        {
            var p = ctx.painter2D;
            var c = contentRect.center;
            float r = Mathf.Min(contentRect.width, contentRect.height) * 0.5f - 4f;
            if (r < 4) return;
            p.lineWidth = 5; p.lineCap = LineCap.Round;
            p.strokeColor = Empty;
            p.BeginPath(); p.Arc(c, r, 0, 360); p.Stroke();
            if (_value < 0.01f) return;
            p.strokeColor = Full;
            p.BeginPath(); p.Arc(c, r, -90, -90 + 359.9f * _value); p.Stroke();
        }
    }

    /// <summary>
    /// The playful half of the interface: points and runs, comic words, gold numbers over the toys, the miracle bar,
    /// wishes, today's tasks and gift, ranks, and the guided first prank.
    /// </summary>
    public sealed partial class UIRoot
    {
        VisualElement _rank, _rankFill, _rankDot, _run, _runLeft, _miracle, _wish, _pick, _todayPane, _todayRows, _wishCard;
        Label _rankTitle, _rankPoints, _runTimes, _runCount, _runTotal, _miracleName, _wishName, _todayHead, _menuRank;
        Gauge _miracleGauge;
        UIIcon _miracleIcon;
        Button _todayBtn;
        readonly List<Button> _night = new List<Button>();
        VisualElement[] _hudBlocks;
        PowerType _favourite = PowerType.FrogRain;
        float _runOverUntil, _runBump = 9, _shownPoints = -1;
        int _shownCombo;
        string _todaySig = "";

        static string N(long n) => n.ToString("N0", CultureInfo.InvariantCulture);

        static VisualElement Div(params string[] classes)
        {
            var v = new VisualElement();
            foreach (var c in classes) v.AddToClassList(c);
            return v;
        }

        // ------------------------------------------------------------------ building it

        void BuildPlay()
        {
            // the player's standing, top right: tap it for ranks, records, tasks and the gift
            _rank = Div("rank");
            _rankTitle = L("", "rank-title"); _rankPoints = L("", "rank-points");
            _rank.Add(Row(_rankTitle, Spacer(), _rankPoints));
            var track = Div("rank-track"); _rankFill = Div("rank-fill"); track.Add(_rankFill);
            _rank.Add(track);
            _rankDot = Div("rank-dot"); _rankDot.pickingMode = PickingMode.Ignore;
            _rank.Add(_rankDot);
            _rank.RegisterCallback<ClickEvent>(_ => { if (_hud.ClassListContains("lesson")) return; Audio?.Ui("select"); ShowMischief(); });
            _hud.Add(_rank);

            // the run of mishaps
            _run = Div("run"); _run.pickingMode = PickingMode.Ignore;
            _runTimes = L("", "run-times"); _runCount = L("", "run-count"); _runTotal = L("", "run-total");
            var words = Div("run-words"); words.Add(_runCount); words.Add(_runTotal);
            _run.Add(RowOf("run-row", _runTimes, words));
            var left = Div("run-track"); _runLeft = Div("run-left"); left.Add(_runLeft);
            _run.Add(left);
            _run.Query<VisualElement>().ForEach(v => v.pickingMode = PickingMode.Ignore);
            _hud.Add(_run);
            Show(_run, false);

            // miracles and wishes are two more orbs: at the ends of the power bar, or above it on a phone held upright
            var bar = _hud.Q(className: "powerbar");
            _miracle = Div("power", "orb-miracle");
            _miracleGauge = new Gauge(); _miracle.Add(_miracleGauge);
            _miracleIcon = new UIIcon("frog", 34); _miracle.Add(_miracleIcon);
            _miracleName = L("Miracle", "power-name"); _miracle.Add(_miracleName);
            _miracle.RegisterCallback<ClickEvent>(_ => { Audio?.Ui("select"); TapMiracle(); });
            bar.Add(_miracle);
            _wish = Div("power", "orb-wish");
            _wish.Add(new UIIcon("wish", 32));
            _wishName = L("", "power-name"); _wish.Add(_wishName);
            // what a press on it means is settled when the finger comes down: until it comes up, a card can have come or gone by itself
            bool there = false;
            _wish.RegisterCallback<PointerDownEvent>(_ => there = WishShown);
            _wish.RegisterCallback<ClickEvent>(_ =>
            {
                Audio?.Ui("select");
                if (there) _wishCard?.RemoveFromHierarchy();
                else if (S.Wishes.Current != null) { MakeRoom(); ClearCards(); ShowWishCard(S.Wishes.Current, 20f); }
            });
            bar.Insert(0, _wish);
            Show(_wish, false);

            // hurry through the night
            foreach (var home in new[] { _hud.Q(className: "pbar-row"), _hud.Q(className: "timebar") })
            {
                var b = IconBtn("moon", () => { S.SkipNight(); }, "Skip to the morning", 18, home.ClassListContains("pbar-row") ? "pbtn" : "timebtn", "btn-night");
                home.Insert(home.ClassListContains("pbar-row") ? home.childCount : 0, b);
                _night.Add(b);
                Show(b, false);
            }

            // today's tasks share the side column with the goals and the chronicle
            _todayPane = Div("pane-today"); _todayPane.pickingMode = PickingMode.Ignore;
            var today = Panel("objective");
            _todayHead = L("", "h2"); today.Add(_todayHead);
            _todayRows = new VisualElement(); today.Add(_todayRows);
            _todayBtn = Btn("", () => { if (!Profile.Data.giftTaken) ShowGift(); else OpenChest(); }, "btn-primary", "btn-wrap");
            today.Add(_todayBtn);
            _todayPane.Add(today);
            _hudBlocks = new[] { _hud.Q(className: "leftcol"), _hud.Q(className: "powerbar"), _hud.Q(className: "topbar"), _hud.Q(className: "pbar"), _stack };
            var column = _hud.Q(className: "leftcol");
            column.Insert(column.IndexOf(_hud.Q(className: "pane-chron")), _todayPane);

            _arrow = new UIIcon("arrow", 64) { Tint = new Color(1f, 0.82f, 0.4f) };
            _arrow.style.position = Position.Absolute; _arrow.style.left = 0; _arrow.style.top = 0;
            _arrow.usageHints = UsageHints.DynamicTransform;
            _bannerLayer.Add(_arrow);
            Show(_arrow, false);

            // a press anywhere else puts the list of miracles away (these two buttons see to it themselves, when the finger comes up:
            // until then, whatever had been waiting behind the list must not come into the picture)
            _root.RegisterCallback<PointerDownEvent>(e =>
            {
                if (_pick == null || !(e.target is VisualElement v)) return;
                bool On(VisualElement b) => v == b || b.Contains(v);
                if (!On(_pick) && !On(_miracle) && !On(_wish)) ClosePick();
            }, TrickleDown.TrickleDown);

            S.Score.OnPoints += Scored;
            S.Score.OnRun += RunOver;
            _rankShown = Profile.Rank;
            // (the page at the end of a round tells of the ranks it has brought)
            S.Score.OnRank += r => { if (_rankShown >= r) _rankShown = r - 1; if (S.Round == null) Soon("rank", Weight.Rank, 3.6f, 600f, RankCard); };
            S.Score.OnCharged += Charged;
            S.Wishes.OnWish += w => Soon("wish", Weight.Wish, 9f, 20f, () => { if (S.Wishes.Current != w) return null; Audio?.Ui("pop"); return ShowWishCard(w, 9f); });
            S.Wishes.OnGranted += WishGranted;
            S.OnWelcomeBack += WelcomeBack;
            S.OnActed += LessonActed;
            S.Hand.OnTaken += LessonTook;
            S.Hand.OnHit += LessonHit;
            S.OnPaper += MorningPaper;
            Today.OnTaskDone += TaskDone;
            Today.OnAllDone += AllTasksDone;
            Today.Roll();
        }

        void OnDestroy()
        {
            Today.OnTaskDone -= TaskDone;
            Today.OnAllDone -= AllTasksDone;
            Profile.Save();
        }

        void Charged()
        {
            if (S.Mode != SessionMode.Playing || !S.World.Mischief || _lesson != Lesson.None) return;
            Audio?.Ui("charged");
            if (S.Round == null) { if (_rankShown >= Profile.Rank) Toast("A miracle is ready."); }
            else if (Profile.Data.rushRounds < 2) Toast(Miracles.Of(S.Round.Village.miracle).name + " is ready. Tap it, then tap a crowd.");   // later on the orb says enough
        }

        void TaskDone(Today.Task t) { Audio?.Ui("codex"); Toast("Task done: " + t.text); }
        void AllTasksDone() => Toast("All three tasks done. Today's chest is yours to open.");

        // ------------------------------------------------------------------ every frame

        /// <summary>Where a point in the world is on a layer of the interface; null when it is behind the camera.</summary>
        Vector2? OnLayer(VisualElement layer, Vector3 world)
        {
            if (Rig == null || Rig.Cam == null || _root.panel == null) return null;
            var sp = Rig.Cam.WorldToScreenPoint(world);
            if (sp.z < 0.1f) return null;
            var p = RuntimePanelUtils.ScreenToPanel(_root.panel, new Vector2(sp.x, Frame.Height - sp.y));
            var at = layer.layout.position;
            return float.IsNaN(at.x) ? p : p - at;
        }

        bool Playing => S.Mode == SessionMode.Playing && S.World != null;

        void TickPlay()
        {
            float now = Time.unscaledTime;
            bool playing = Playing, mischief = playing && S.World.Mischief;
            TickWords();
            TickBadges(S.Round != null && _modal.childCount == 0 && !_timelineOpen && !S.Busy && (!PC.Active.HasValue || PC.Active == PowerType.Nudge) && !(S.Round != null && S.Round.TimeUp));
            TickLesson();
            TickPaper();

            // on a phone held sideways the page about someone needs its place
            Show(_rank, playing && S.Round == null && !(Reading && !_root.ClassListContains("portrait")));
            Show(_miracle, mischief);
            PC.Keys = !_hud.ClassListContains("lesson");
            var wish = mischief && _lesson == Lesson.None ? S.Wishes.Current : null;
            Show(_wish, wish != null);
            S.View.Wisher = wish?.wisher ?? -1;
            if (wish == null && _wishCard != null) { _wishCard.RemoveFromHierarchy(); _wishCard = null; }
            if (!playing) { Show(_run, false); if (_pick != null) ClosePick(); return; }

            RefreshTicketSoon();

            // points roll up to their new value
            long points = Profile.Data.points;
            if (_shownPoints < 0 || _shownPoints > points) _shownPoints = points;
            _shownPoints = Mathf.MoveTowards(_shownPoints, points, Mathf.Max(60f, (points - _shownPoints) * 3f) * Time.unscaledDeltaTime);
            _rankPoints.text = N((long)Mathf.Round(_shownPoints));
            _rankTitle.text = Profile.Title(Profile.Rank);
            _rankFill.style.width = new Length(Profile.RankProgress * 100, LengthUnit.Percent);
            Show(_rankDot, Profile.Data.guided && S.World != null && S.World.Mischief && (!Profile.Data.giftTaken || Today.ChestReady));

            // the run: live while it lasts, then what it came to
            int combo = S.Score.Combo;
            bool over = combo < 2 && now < _runOverUntil;
            Show(_run, combo >= 2 || over);
            if (combo >= 2)
            {
                _run.RemoveFromClassList("run-over");
                _runTimes.text = "x" + S.Score.Multiplier;
                _runCount.text = combo + " in a row";
                _runTotal.text = "+" + N(S.Score.RunPoints);
                _runLeft.style.width = new Length(S.Score.Left * 100, LengthUnit.Percent);
                for (int i = 1; i <= 4; i++) _run.EnableInClassList("run-" + i, Mathf.Min(4, S.Score.Multiplier) == i);
            }
            _runBump += Time.unscaledDeltaTime;
            float s = GameSettings.ReduceMotion ? 1 : 1 + 0.22f * Mathf.Exp(-_runBump * 9f) * Mathf.Cos(_runBump * 22f);
            _run.style.scale = new Scale(new Vector3(s, s, 1));

            if (mischief)
            {
                bool ready = S.Score.Charged, armed = PC.Active.HasValue && World.IsMiracle(PC.Active.Value);
                _miracleGauge.Value = S.Score.Bar;
                _miracle.EnableInClassList("orb-ready", ready);
                _miracle.EnableInClassList("power-on", armed);
                _miracleName.text = armed ? "Aim" : ready ? "Ready!" : "Miracle";
                string icon = Miracles.Of(armed ? PC.Active.Value : S.Round != null ? S.Round.Village.miracle : _favourite).icon;
                if (_miracleIcon.Kind != icon) _miracleIcon.Set(icon);
                float beat = ready && !armed && !GameSettings.ReduceMotion ? 1 + Mathf.Sin(now * 5f) * 0.05f : 1;
                if (!armed) _miracle.style.scale = new Scale(new Vector3(beat, beat, 1)); else _miracle.style.scale = StyleKeyword.Null;
            }
            if (wish != null)
            {
                _wishName.text = S.World.GetCitizen(wish.wisher)?.firstName ?? "Wish";
                _wishName.EnableInClassList("power-name-long", _wishName.text.Length > 7);
                _wish.EnableInClassList("power-on", WishShown);
            }
            double hour = SimTime.HourOfDay((long)S.DisplayTime);
            bool night = (hour >= 21.5 || hour < 5.5) && _lesson == Lesson.None;
            foreach (var b in _night) { Show(b, night || S.SkippingNight); b.EnableInClassList("btn-on", S.SkippingNight); }
            TickBedtime(night && mischief);

            // Pop-ups at the bottom are one column that never overlaps itself; short messages go on top of it, where the words
            // that rise from the people don't run into them.
            bool upright = _root.ClassListContains("portrait");
            float h = upright && Reading ? _inspector.layout.height + 14 : _stack.layout.height;   // an open card hides the pop-ups
            // (held upright, the button of the miracle stands on its own above the others, and rises when it is chosen)
            float from = (upright ? _miracle.ClassListContains("power-on") ? 190 : 176 : _root.ClassListContains("compact") ? 104 : 124) + (float.IsNaN(h) ? 0 : h);
            if (_lessonCard != null && _lessonCard.layout.y > _bannerLayer.layout.height * 0.4f) from = Mathf.Max(from, _bannerLayer.layout.height - _lessonCard.layout.y + 6);
            _toasts.style.bottom = _safeBottom + from;
        }

        float _ticketTick;
        void RefreshTicketSoon()
        {
            if (Time.unscaledTime < _ticketTick || !_root.ClassListContains("compact") || S.Challenge == null || S.World == null) return;
            _ticketTick = Time.unscaledTime + 0.25f;
            RefreshTicket();
        }

        float _dayLook;
        bool _giftDue;
        float _giftFrom;

        /// <summary>The parts that need no more than a few looks a second.</summary>
        void RefreshPlay()
        {
            if (!Playing) return;
            _root.EnableInClassList("inspecting", _inspector.style.display == DisplayStyle.Flex);
            if (S.Round != null) return;    // gifts and tasks belong to the village
            var d = Profile.Data;
            // A phone keeps a game open for days: the new day comes with its gift and its tasks all the same, once nothing is going on.
            if (Time.unscaledTime > _dayLook) { _dayLook = Time.unscaledTime + 2; if (Today.Roll()) _giftDue = d.guided; }
            if (_giftDue && S.World.Mischief && Calm && S.Score.Combo == 0 && Time.unscaledTime > _giftFrom && _inspector.style.display != DisplayStyle.Flex)
            {
                _giftDue = false;
                if (!d.giftTaken) ShowGift();
            }
            string sig = $"{d.day}|{d.progress[0]}|{d.progress[1]}|{d.progress[2]}|{d.giftTaken}|{d.chestTaken}|{d.guided}";
            if (sig == _todaySig) return;
            _todaySig = sig;
            var tasks = Today.Tasks;
            int done = 0;
            _todayRows.Clear();
            for (int i = 0; i < 3; i++) { if (d.progress[i] >= tasks[i].need) done++; _todayRows.Add(TaskRow(tasks[i], d.progress[i])); }
            _todayHead.text = $"TODAY  ·  {done}/3";
            Show(_todayBtn, d.guided && (!d.giftTaken || Today.ChestReady));
            _todayBtn.text = !d.giftTaken ? "Today's gift" : "Open the chest";
        }

        static VisualElement TaskRow(Today.Task t, int have)
        {
            bool done = have >= t.need;
            var ic = new UIIcon(done ? "check" : "dotEmpty", 14) { Tint = done ? new Color(0.6f, 0.95f, 0.55f) : new Color(1, 1, 1, 0.5f) };
            var text = L(" " + t.text, done ? "small" : "tiny"); text.style.flexShrink = 1;
            var row = Row(ic, text, Spacer(), L(done ? "" : N(have) + "/" + N(t.need), "tiny", "gold", "whole"));
            row.style.flexShrink = 0;
            return row;
        }

        // ------------------------------------------------------------------ comic words

        sealed class Word { public Label e; public Vector3 at; public float born, life, lift; public Rect place; }
        readonly List<Word> _words = new List<Word>();
        readonly Stack<Label> _spareWords = new Stack<Label>();
        float _wordNext;

        static string One(int id, params string[] of) => of[Mathf.Abs(id) % of.Length];

        /// <summary>What it sounded like, in the letters of a comic strip.</summary>
        static string Sounds(SimEvent e)
        {
            switch (e.look)
            {
                case Look.Fly: return One(e.id, "WHEEE!", "YAHOO!", "UP WE GO!");
                case Look.Bonk: return One(e.id, "BONK!", "TOK!", "DONK!");
                case Look.Butt: return One(e.id, "BAAAM!", "BUTTED!");
                case Look.Slip: return One(e.id, "WHOOPS!", "SLIIIP!");
                case Look.Fall: return One(e.id, "OOF!", "THUMP!", "OUCH!");
                case Look.Bowled: return One(e.id, "WHAM!", "BOWLED!", "KNOCKOUT!");
                case Look.Splat: return One(e.id, "SPLAT!", "SPLOSH!", "JUICY!");
                case Look.Sheet: return "BOO!";
                case Look.Bees: return "BZZZ!";
                case Look.Frog: return "RIBBIT!";
                case Look.Bell: return "DONG!";
                case Look.Dance: return "DANCE!";
                case Look.Wonder: return "OOOH!";
                case Look.Laugh: return "HA HA!";
            }
            switch (e.type)
            {
                case SimEventType.Strike: return e.title.Contains("sweep") ? "CLEAN SWEEP!" : "STRIKE!";
                case SimEventType.Trip: return One(e.id, "OOPS!", "OOF!");
                case SimEventType.Laughter: return "HA HA!";
                case SimEventType.Quarrel: case SimEventType.Brawl: return "HEY!";
                case SimEventType.Panic: return "EEEK!";
                case SimEventType.FireStarted: return "FIRE!";
                case SimEventType.CartRoll: return "LOOK OUT!";
                case SimEventType.Meeting: case SimEventType.Friendship: return "HELLO!";
                case SimEventType.Courtship: case SimEventType.Marriage: return "AWWW!";
                case SimEventType.Spark: return "AHA!";
                case SimEventType.WellBroken: case SimEventType.BuildingDestroyed: return "CRASH!";
                default: return "";
            }
        }

        void Say(Vector3 at, string word, string under, string look, float life)
        {
            if (_words.Count >= 6) { Retire(_words[0]); _words.RemoveAt(0); }
            // a strike has the stage to itself
            if (look == "word-strike") foreach (var w in _words) w.life = Mathf.Min(w.life, Time.unscaledTime - w.born + 0.35f);
            var l = _spareWords.Count > 0 ? _spareWords.Pop() : new Label { pickingMode = PickingMode.Ignore, usageHints = UsageHints.DynamicTransform };
            l.ClearClassList();
            l.AddToClassList("word"); l.AddToClassList(look);
            l.text = word.Length > 0 && under.Length > 0 ? word + "\n<size=68%>" + under + "</size>" : word + under;
            l.style.opacity = 0;
            if (l.parent == null) _floating.Add(l);
            _words.Add(new Word { e = l, at = at, born = Time.unscaledTime, life = life });
        }

        void Retire(Word w) { w.e.RemoveFromHierarchy(); _spareWords.Push(w.e); }

        void TickWords()
        {
            float now = Time.unscaledTime;
            bool hide = _modal.childCount > 0 || _timelineOpen || S.Mode == SessionMode.Menu;
            var area = _floating.layout;
            bool upright = _root.ClassListContains("portrait");
            float top = upright ? 118 : 104, bottom = area.height - (upright ? 176 : 112);
            // the counter of the run has its place to itself
            var counter = _run.style.display == DisplayStyle.Flex && !float.IsNaN(_run.layout.width) ? _hud.ChangeCoordinatesTo(_floating, _run.layout) : default;
            for (int i = _words.Count - 1; i >= 0; i--)   // the newest has its place first
            {
                var w = _words[i];
                float t = now - w.born, u = t / w.life;
                if (u >= 1 || S.Mode == SessionMode.Menu) { Retire(w); _words.RemoveAt(i); continue; }
                var p = hide ? null : OnLayer(_floating, w.at);
                var size = w.e.layout.size;
                w.place = default;
                // far outside the picture there is nothing to put a word to
                if (!p.HasValue || float.IsNaN(size.x) || size.x < 1 || p.Value.x < -70 || p.Value.x > area.width + 70 || p.Value.y < -40 || p.Value.y > area.height + 90) { w.e.style.opacity = 0; continue; }
                float rise = GameSettings.ReduceMotion ? 0 : 46f * (1 - Mathf.Pow(1 - u, 2.2f));
                float pop = GameSettings.ReduceMotion ? 1 : t < 0.11f ? Mathf.Lerp(0.35f, 1.24f, t / 0.11f) : 1 + 0.24f * Mathf.Exp(-(t - 0.11f) * 14f);
                // whole words only, between the bars at the top and the bottom
                float x = Mathf.Clamp(p.Value.x - size.x * 0.5f, 6, Mathf.Max(6, area.width - size.x - 6));
                float roof = counter.width > 0 && x < counter.xMax + 4 && x + size.x > counter.xMin - 4 ? Mathf.Max(top, counter.yMax + 2) : top;
                var at = new Rect(x, Mathf.Clamp(p.Value.y - size.y - rise, roof, Mathf.Max(roof, bottom - size.y)), size.x, size.y);
                // and one above the other, never through each other: moving out of one's way can put it in another's, so look again
                float lift = _captionPlace.width > 0 && at.Overlaps(_captionPlace) ? at.yMax - _captionPlace.yMin : 0;
                for (int k = i + 1, looks = 0; k < _words.Count && looks < 40; k++, looks++)
                {
                    var o = _words[k].place;
                    var mine = new Rect(at.x, at.y - lift, at.width, at.height);
                    float into = mine.yMax - o.yMin - size.y * 0.08f;
                    if (o.width > 0 && into > 0.5f && mine.Overlaps(o)) { lift += into; k = i; }
                }
                w.lift = t < 0.02f ? lift : Mathf.Lerp(w.lift, lift, 1 - Mathf.Exp(-Time.unscaledDeltaTime * 16f));
                at.y -= w.lift;
                w.place = at;
                w.e.style.opacity = at.y < top - 30 || at.y < roof - 10 && roof > top ? 0 : Mathf.Clamp01((1 - u) * 3.2f);
                w.e.style.translate = new Translate(at.x, at.y);
                w.e.style.scale = new Scale(new Vector3(pop, pop, 1));
            }
        }

        void Scored(SimEvent e, int points)
        {
            if (!Playing) return;
            int n = S.Score.Combo;
            if (n > _shownCombo) { Audio?.Combo(n); _runBump = 0; }
            _shownCombo = n;
            if (!e.hasPos || S.SpeedIndex > 2 || Rig.Distance > 170) return;
            // (taking a melon off its stall is worth something, but the word belongs to whoever it finds)
            if ((e.type == SimEventType.Prank || e.type == SimEventType.Miracle) && S.Hand != null && S.Hand.On && Sounds(e).Length == 0) return;
            var at = TerrainBuilder.Ground(e.pos) + Vector3.up * 2.7f;
            bool strike = e.type == SimEventType.Strike;
            // when it rains accidents, a word for one in three says it better than a word for each
            if (!strike && Time.unscaledTime < _wordNext) return;
            _wordNext = Time.unscaledTime + (S.Score.Combo > 8 ? 0.34f : 0.16f);
            Say(strike ? at + Vector3.up * 1.6f : at, Sounds(e), "+" + N(points), strike ? "word-strike" : "word-" + Mathf.Min(4, S.Score.Multiplier), strike ? 2.2f : 1.5f);
        }

        static string Praise(int n) => n >= 25 ? "CATASTROPHE!" : n >= 16 ? "MAGNIFICENT!" : n >= 10 ? "WICKED!" : n >= 6 ? "NAUGHTY!" : "NICE ONE!";

        void RunOver(int n, int points)
        {
            _shownCombo = 0;
            if (n < 3 || !Playing) { _runOverUntil = 0; return; }
            _runOverUntil = Time.unscaledTime + 2.6f;
            _runBump = 0;
            _run.AddToClassList("run-over");
            _runTimes.text = Praise(n);
            _runCount.text = n + " in a row";
            _runTotal.text = "+" + N(points);
            if (n >= 6) Audio?.Ui("tada");
        }

        // ------------------------------------------------------------------ gold numbers over the toys

        sealed class Badge { public VisualElement e; public Label n; public UIIcon tip; public Prop prop; public bool away; public int reach, slot; public float lean; public Vector2 aside; }
        readonly Dictionary<int, Badge> _badges = new Dictionary<int, Badge>();

        Badge NewBadge(Prop p)
        {
            var b = new Badge { e = Div("badge"), n = L("", "badge-n"), tip = new UIIcon("play1", 13) { Tint = new Color(1f, 0.85f, 0.45f) }, prop = p };
            b.e.usageHints = UsageHints.DynamicTransform;
            b.n.pickingMode = PickingMode.Ignore;
            b.tip.style.position = Position.Absolute;
            b.e.Add(b.n); b.e.Add(b.tip);
            b.e.RegisterCallback<ClickEvent>(_ =>
            {
                // (against the clock it goes off at once, and the camera follows, unless somebody would rather do that themselves)
                if (b.away && (S.Round == null || GameSettings.ReduceMotion || !GameSettings.Cinematics)) { Audio?.Ui("select"); Rig.Follow = null; Rig.FocusOn(TerrainBuilder.Ground(b.prop.pos), 42, GameSettings.ReduceMotion ? 0.01f : 0.9f); }
                else if (S.AcceptsInput) PC.Push(b.prop);
            });
            _floating.Add(b.e);
            return b;
        }

        /// <summary>
        /// Over every toy, how many people it would catch if it went off now. The best ones that are out of view wait at
        /// the edge of the screen: a tap takes the camera there.
        /// </summary>
        void TickBadges(bool on)
        {
            if (S.World == null) return;
            foreach (var b in _badges.Values) if (!on || b.prop == null || !S.World.Props.Contains(b.prop)) Show(b.e, false);
            if (!on) return;
            var area = _floating.layout;
            if (float.IsNaN(area.width) || area.width < 50) return;
            bool upright = _root.ClassListContains("portrait"), compact = _root.ClassListContains("compact");
            bool rush = S.Round != null;
            // (down there they stay clear of the short messages)
            var inner = upright ? Rect.MinMaxRect(30, 184, area.width - 30, area.height - 250) : Rect.MinMaxRect(compact || rush ? 36 : 372, compact || rush ? 150 : 140, area.width - 36, area.height - (compact ? 176 : 200));
            FindCovers();
            // on a phone held upright, cards and pages come up from the bottom: the numbers at the edge stay above them
            if (upright) foreach (var cover in _covers) if (cover.width > area.width * 0.7f && cover.yMin > area.height * 0.35f) inner.yMax = Mathf.Min(inner.yMax, cover.yMin - 14);
            // against the clock its card and the counter of the run stand at the top in the middle. The numbers up there keep
            // beside them, or below them on a phone held upright, which has no room beside them
            _middle = rush && !upright ? 262 : 0;
            if (rush && upright)
            {
                inner.yMin = 212;
                float below = _rushCard.worldBound.yMax - _floating.worldBound.yMin + 30;
                if (_rushCard.resolvedStyle.display != DisplayStyle.None && below > inner.yMin) inner.yMin = below;
            }
            // the best ones that are out of view: two in the village, where there is time to look around, more against the clock,
            // and there even somebody all alone: most toys are out of view on a phone, and nothing is worse than nothing to push
            int room = !rush ? 2 : upright ? 3 : 4, least = rush ? 0 : 2;
            _far.Clear();
            foreach (var p in S.World.Props)
            {
                if (_lesson != Lesson.None || !World.IsToy(p.type) || World.Gathers(p.type)) continue;
                int n = S.View.Reach(p);
                if (n <= least) continue;
                int i = _far.Count;
                while (i > 0 && _far[i - 1].n < n) i--;
                if (i >= room) continue;
                var at = OnLayer(_floating, TerrainBuilder.Ground(p.pos) + Vector3.up * (ToyView.Lift(p.type) + 1.5f));
                if (Inside(at, area)) continue;
                _far.Insert(i, (p.id, n));
                if (_far.Count > room) _far.RemoveAt(room);
            }
            bool Far(int id) { foreach (var f in _far) if (f.id == id) return true; return false; }
            _seats.Clear(); _away.Clear();
            foreach (var p in S.World.Props)
            {
                if (!World.IsToy(p.type)) continue;
                if (!_badges.TryGetValue(p.id, out var b) || b.prop != p) { if (b != null) b.e.RemoveFromHierarchy(); _badges[p.id] = b = NewBadge(p); }
                int n = S.View.Reach(p);
                if (_lesson != Lesson.None) n = 0;
                b.reach = n;
                bool crowd = World.Gathers(p.type);   // not people who go down, but people who come running
                if (n <= (crowd ? 3 : 0)) { Show(b.e, false); continue; }
                var at = OnLayer(_floating, TerrainBuilder.Ground(p.pos) + Vector3.up * (ToyView.Lift(p.type) + 1.5f));
                b.away = !Inside(at, area);
                if (!b.away)
                {
                    var spot = Beside(at.Value, area);
                    _seats.Add(spot);
                    b.aside = Vector2.Lerp(b.aside, spot - at.Value, 1 - Mathf.Exp(-Time.unscaledDeltaTime * 12f));
                    PutBadge(b, at.Value + b.aside);
                }
                else if (Far(p.id)) _away.Add(b);   // when all the others sit where they belong
                else Show(b.e, false);
            }
            foreach (var b in _away)
            {
                var local = Rig.Cam.transform.InverseTransformPoint(TerrainBuilder.Ground(b.prop.pos) + Vector3.up * (ToyView.Lift(b.prop.type) + 1.5f));
                var dir = new Vector2(local.x, -local.y);
                if (local.z < 0) dir = new Vector2(local.x, Mathf.Abs(local.y) + 1);   // behind the camera is towards the bottom of the picture
                dir.Normalize();
                float k = Mathf.Min(dir.x == 0 ? 9999 : inner.width * 0.5f / Mathf.Abs(dir.x), dir.y == 0 ? 9999 : inner.height * 0.5f / Mathf.Abs(dir.y));
                var spot = inner.center + dir * k;
                if (spot.y < inner.yMin + 1) spot.x = inner.center.x + Aside(b, spot.x - inner.center.x);
                spot = Seat(b, spot, inner);
                _seats.Add(spot);
                b.tip.style.rotate = new Rotate(Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);
                b.tip.style.left = 16 + dir.x * 26; b.tip.style.top = 16 + dir.y * 26;
                PutBadge(b, spot);
            }
        }

        readonly List<(int id, int n)> _far = new List<(int, int)>();
        readonly List<Vector2> _seats = new List<Vector2>();
        readonly List<Badge> _away = new List<Badge>();
        float _middle;      // this far to both sides of its middle, the upper edge is taken

        /// <summary>Out of the taken middle of the upper edge, to the side something lies on. It changes sides only when that is plain.</summary>
        float Aside(Badge b, float x)
        {
            if (Mathf.Abs(x) >= _middle) { b.lean = 0; return x; }
            if (b.lean == 0 || x * b.lean < -60) b.lean = x < 0 ? -1 : 1;
            return _middle * b.lean;
        }

        void PutBadge(Badge b, Vector2 at)
        {
            bool crowd = World.Gathers(b.prop.type), hot = b.reach >= 3 && !crowd;
            Show(b.tip, b.away);
            Show(b.e, true);
            b.n.text = b.reach.ToString();
            b.e.EnableInClassList("badge-hot", hot);
            b.e.EnableInClassList("badge-crowd", crowd);
            b.e.EnableInClassList("badge-away", b.away);
            float beat = hot && !GameSettings.ReduceMotion ? 1.08f + Mathf.Abs(Mathf.Sin(Time.unscaledTime * 4.5f)) * 0.16f : 1;
            b.e.style.translate = new Translate(at.x - 23, at.y - 23);
            b.e.style.scale = new Scale(new Vector3(beat, beat, 1));
        }

        /// <summary>Two toys can stand close together in the picture: the second number moves just far enough to leave the first readable.</summary>
        Vector2 Beside(Vector2 at, Rect area)
        {
            const float room = 50;
            for (int look = 0; look < 4; look++)
            {
                bool moved = false;
                foreach (var s in _seats)
                {
                    var d = at - s;
                    if (d.sqrMagnitude >= room * room - 1) continue;
                    at = s + (d.sqrMagnitude < 1 ? Vector2.up : d.normalized) * room;
                    moved = true;
                }
                if (!moved) break;
            }
            return new Vector2(Mathf.Clamp(at.x, 24, Mathf.Max(24, area.width - 24)), at.y);
        }

        /// <summary>
        /// A place at the edge for the number of something out of view: where it lies, or else a little further along the edge,
        /// so that no two numbers cover each other. One that had to move stays there until its own place is well clear.
        /// </summary>
        Vector2 Seat(Badge b, Vector2 spot, Rect inner)
        {
            bool side = Mathf.Abs(spot.x - inner.xMin) < 2 || Mathf.Abs(spot.x - inner.xMax) < 2;
            Vector2 Slot(int i) { float off = (i + 1) / 2 * (i % 2 == 1 ? 30f : -30f); return side ? new Vector2(spot.x, spot.y + off) : new Vector2(spot.x + off, spot.y); }
            bool Free(Vector2 p, float room)
            {
                if (p.x < inner.xMin - 1 || p.x > inner.xMax + 1 || p.y < inner.yMin - 1 || p.y > inner.yMax + 1) return false;
                if (p.y < inner.yMin + 1 && Mathf.Abs(p.x - inner.center.x) < _middle - 1) return false;
                foreach (var s in _seats) if ((s - p).sqrMagnitude < room * room) return false;
                return true;
            }
            if (Free(spot, b.slot == 0 ? 56 : 70)) { b.slot = 0; return spot; }
            if (b.slot > 0 && Free(Slot(b.slot), 56)) return Slot(b.slot);
            for (int i = 1; i < 13; i++) if (Free(Slot(i), 56)) { b.slot = i; return Slot(i); }
            return spot;
        }

        bool Inside(Vector2? at, Rect area) =>
            at.HasValue && at.Value.x > 22 && at.Value.x < area.width - 22 && at.Value.y > 22 && at.Value.y < area.height - 30 && !Covered(at.Value);

        readonly List<Rect> _covers = new List<Rect>();

        /// <summary>Where the interface is right now, on the layer of the gold numbers.</summary>
        void FindCovers()
        {
            _covers.Clear();
            void Cover(VisualElement v)
            {
                if (v == null || v.panel == null || v.resolvedStyle.display == DisplayStyle.None) return;
                var r = v.worldBound;
                if (r.width < 2 || r.height < 2 || float.IsNaN(r.width)) return;
                r.position -= _floating.worldBound.position;
                _covers.Add(new Rect(r.x - 14, r.y - 14, r.width + 28, r.height + 28));
            }
            Cover(_rank); if (_run.resolvedStyle.display != DisplayStyle.None) Cover(_run);
            Cover(_pick); Cover(_inspector); Cover(_rush); Cover(_rushCard);
            foreach (var v in _hudBlocks) foreach (var ch in v.Children()) Cover(ch);
        }

        bool Covered(Vector2 p)
        {
            foreach (var r in _covers) if (r.Contains(p)) return true;
            return false;
        }

        // ------------------------------------------------------------------ miracles

        void TapMiracle()
        {
            if (_lesson == Lesson.Miracle) { if (PC.Active != PowerType.FrogRain) Arm(PowerType.FrogRain); return; }   // no list to choose from yet
            if (PC.Active.HasValue && World.IsMiracle(PC.Active.Value)) { PC.Select(null); RefreshPowers(); return; }
            if (S.Round != null)
            {
                // everybody has the same one here, and there is no time to read a list
                if (S.Round.TimeUp) return;
                if (S.Score.Charged) Arm(S.Round.Village.miracle); else Toast("Every mishap you cause fills it a little.");
                return;
            }
            if (_pick != null) { ClosePick(); return; }
            int open = 0;
            foreach (var m in Miracles.All) if (Miracles.Unlocked(m.power)) open++;
            if (S.Score.Charged && open == 1) { Arm(Miracles.All[0].power); return; }
            OpenPick();
        }

        void Arm(PowerType p) { if (S.Round == null) _favourite = p; ClosePick(); if (PC.Active != p) PC.Select(p); RefreshPowers(); }

        /// <summary>
        /// Something has been asked for that comes up at the bottom. What would hide it goes first: the list of miracles and a power
        /// that was about to be used, and on a small screen the drawer and the page about somebody, too.
        /// </summary>
        void MakeRoom()
        {
            ClosePick();
            if (PC.Active.HasValue) { PC.Select(null); RefreshPowers(); }
            if (!_root.ClassListContains("compact")) return;
            SetDrawer("drawer-closed");
            if (Reading) CloseInspector();
        }

        void OpenPick()
        {
            MakeRoom();
            bool ready = S.Score.Charged;
            _toasts.Clear();
            _pick = Panel("pick");
            _pick.Add(L(ready ? "CHOOSE A MIRACLE" : $"MIRACLE BAR  ·  {Mathf.FloorToInt(Profile.Data.charge * 100)}%", "h2"));
            if (!ready)
            {
                var how = Div("pick-how");
                how.Add(L("Every mishap you cause fills it a little.", "tiny"));
                _pick.Add(how);
                Offer(how, Placements.FillMiracle, "Fill it now  (watch ad)", () => { ClosePick(); Rewarded(Placements.FillMiracle, () => S.Score.Charge(1)); });
            }
            foreach (var m in Miracles.All)
            {
                bool open = Miracles.Unlocked(m.power);
                var row = Div("pick-row");
                row.Add(new UIIcon(open ? m.icon : "lock", 26));
                var text = new VisualElement(); text.style.marginLeft = 10; text.style.flexShrink = 1;
                text.Add(L(m.name, "small"));
                if (!open) text.Add(L("Rank: " + Profile.Title(m.rank), "tiny"));
                row.Add(text);
                row.EnableInClassList("btn-disabled", !open || !ready);
                var power = m.power;
                if (open && ready) row.RegisterCallback<ClickEvent>(_ => { Audio?.Ui("select"); Arm(power); });
                _pick.Add(row);
            }
            _hud.Add(_pick);
            PopIn(_pick, 0.25f);
        }

        void ClosePick() { _pick?.RemoveFromHierarchy(); _pick = null; }

        // ------------------------------------------------------------------ wishes

        /// <summary>The card of the wish can be seen: it may just as well be there and wait until something else has gone.</summary>
        bool WishShown => _wishCard?.parent != null && _stack.style.display != DisplayStyle.None;

        VisualElement ShowWishCard(Wish w, float seconds)
        {
            _wishCard?.RemoveFromHierarchy();
            var c = S.World?.GetCitizen(w.wisher);
            if (c == null || _lesson != Lesson.None) return null;
            var card = Div("news", "news-wish");
            card.Add(L($"{c.firstName.ToUpperInvariant()} WISHES", "news-kicker"));
            card.Add(L("\u201C" + w.text + "\u201D", "news-title"));
            card.Add(L(w.how, "wish-how"));
            var row = Div("popup-actions");
            row.Add(Btn("Show me", () => { card.RemoveFromHierarchy(); ShowMe(w); }, "btn-primary"));
            row.Add(Btn("Another", () => { card.RemoveFromHierarchy(); S.Wishes.Dismiss(); }, "btn-ghost"));
            row.Add(Spacer());
            row.Add(L("+" + w.points, "wish-points"));
            row.Add(CloseX(card));
            card.Add(row);
            _stack.Add(card);
            _wishCard = card;
            PopIn(card, 0.35f);
            FadeOutAndRemove(card, (long)(seconds * 1000), 400);
            return card;
        }

        /// <summary>Take the camera to what a wish is about, and hand over the right power for it.</summary>
        void ShowMe(Wish w)
        {
            var world = S.World;
            float secs = GameSettings.ReduceMotion ? 0.01f : 1.1f;
            var toy = w.toyId >= 0 ? world.GetProp(w.toyId) : null;
            if (toy != null) { Rig.Follow = null; Rig.FocusOn(TerrainBuilder.Ground(toy.pos), 36, secs); return; }
            int who = w.other >= 0 ? w.other : w.wisher;
            var c = world.GetCitizen(who);
            if (c == null) return;
            Rig.FocusOn(S.View.PositionOf(PickKind.Citizen, who, S.DisplayTime), 34, secs);
            S.View.Selected = new PickResult { kind = PickKind.Citizen, id = who };
            if (w.power.HasValue && World.IsMiracle(w.power.Value)) { if (S.Score.Charged && Miracles.Unlocked(w.power.Value)) Arm(w.power.Value); }
            else if (w.power.HasValue && PC.Active != w.power) { PC.Select(w.power); RefreshPowers(); }
        }

        void WishGranted(Wish w)
        {
            _wishCard?.RemoveFromHierarchy(); _wishCard = null;
            var c = S.World?.GetCitizen(w.wisher);
            Audio?.Ui("charged");
            if (c == null) return;
            var at = S.View.PositionOf(PickKind.Citizen, c.id, S.DisplayTime);
            Say(at + Vector3.up * 2.8f, "THANK YOU!", "+" + w.points, "word-wish", 2.4f);
            Soon("granted", Weight.Granted, 3f, 15f, () => SlimCard("WISH GRANTED", $"{c.firstName} got what they wished for.", "+" + N(w.points), "news-granted", 3f));
        }

        // ------------------------------------------------------------------ ranks, records, tasks and gifts

        int _rankShown;   // the last rank there has been a card for

        /// <summary>However many ranks a good run was worth, there is one card: the title reached and every miracle on the way.</summary>
        int _rankBefore;

        VisualElement RankCard()
        {
            int rank = Profile.Rank, from = _rankShown;
            if (rank <= from) return null;
            _rankBefore = from; _rankShown = rank;
            _bannerLayer.Q(className: "codex-reveal")?.RemoveFromHierarchy();
            var wrap = Div("codex-reveal"); wrap.pickingMode = PickingMode.Ignore;
            var card = Div("codex-card", "rank-card");
            card.Add(L("YOU ARE NOW", "codex-kicker"));
            card.Add(L(Profile.Title(rank), "codex-title", "rank-new"));
            for (int r = from + 1; r <= rank; r++)
            {
                var m = Miracles.At(r);
                if (!m.HasValue) continue;
                var row = Row(new UIIcon(m.Value.icon, 38), L("  New miracle: " + m.Value.name, "news-title"));
                row.style.marginTop = 8;
                card.Add(row);
                _favourite = m.Value.power;
            }
            card.Add(L(S.World != null && S.World.Mischief ? "Your energy is full again, and a miracle is ready." : "Your name is whispered a little louder.", "codex-blurb"));
            _shimmer = Div("codex-shimmer"); card.Add(_shimmer);
            card.Query<VisualElement>().ForEach(v => { if (v != card) v.pickingMode = PickingMode.Ignore; });
            card.RegisterCallback<ClickEvent>(_ => wrap.RemoveFromHierarchy());
            wrap.Add(card);
            _bannerLayer.Add(wrap);
            PopIn(card, 0.6f);
            _shimmerStart = Time.unscaledTime + 0.35f;
            S.View?.Celebrate(Rig.Target);
            Audio?.Ui("rank");
            FadeOutAndRemove(wrap, 3600, 500);
            return wrap;
        }

        /// <summary>Everything about the player in one place: standing, tasks, gift, records and the ladder.</summary>
        void ShowMischief()
        {
            if (_lesson != Lesson.None) return;
            var dim = Modal("Your mischief", out var b, null, 520);
            var d = Profile.Data;
            int rank = Profile.Rank;
            b.Add(L(Profile.Title(rank), "rank-big"));
            var track = Div("rank-track", "rank-track-big"); var fill = Div("rank-fill"); fill.style.width = new Length(Profile.RankProgress * 100, LengthUnit.Percent); track.Add(fill);
            b.Add(track);
            b.Add(L($"{N(d.points)} mischief  ·  {N(Profile.PointsFor(rank + 1) - d.points)} to {Profile.Title(rank + 1)}", "small"));
            var next = Miracles.Next;
            if (next.HasValue) b.Add(Row(new UIIcon(next.Value.icon, 24), L($"  Next miracle: {next.Value.name}, as {Profile.Title(next.Value.rank)}", "small")));

            b.Add(L("TODAY", "h2"));
            var tasks = Today.Tasks;
            for (int i = 0; i < 3; i++) b.Add(TaskRow(tasks[i], d.progress[i]));
            // (a gift is energy and a miracle, too: in a challenge both would be wasted)
            bool home = S.World != null && S.World.Mischief;
            if (!home) b.Add(L(!d.giftTaken || Today.ChestReady ? "Something is waiting for you in your village." : "These can be done in your village.", "tiny"));
            else if (Today.ChestReady) b.Add(Btn("Open the chest", () => { CloseModal(dim); OpenChest(); }, "btn-primary"));
            else b.Add(L(d.chestTaken ? "Today's chest is open. New tasks tomorrow." : $"Do all three for a chest: +{N(Today.ChestPoints)} mischief, full energy and a miracle.", "tiny"));
            if (home && !d.giftTaken) b.Add(Btn("Today's gift", () => { CloseModal(dim); ShowGift(); }, "btn-primary"));

            b.Add(L("RECORDS", "h2"));
            void Line(string what, long n, string unit = "") => b.Add(Row(L(what, "small"), Spacer(), L(n > 0 ? N(n) + unit : "-", "small", "gold", "whole")));
            Line("Longest roll", d.farRoll, " m"); Line("Furthest throw", d.farThrow, " m"); Line("Most skips on the water", d.skips);
            Line("Best day", d.bestDay); Line("Longest run", d.bestCombo); Line("Best run", d.bestRun); Line("Villagers toppled", d.toppled); Line("Strikes", d.strikes);
            Line("Laughs", d.laughs); Line("Wishes granted", d.wishes); Line("Miracles worked", d.miracles);
            if (Rush.Open || d.rushBest > 0) Line("Best Rush", d.rushBest);

            if (_paper != null && !_paper.Quiet) b.Add(Btn("Read the last paper", () => { CloseModal(dim); ShowPaper(_paper, true); }, "btn-ghost"));

            b.Add(L("RANKS", "h2"));
            for (int r = 0; r <= Mathf.Max(Profile.Ranks - 1, rank + 1); r++)
            {
                if (r >= Profile.Ranks && r < rank) continue;   // above the last title only the latest and the next
                bool have = r <= rank;
                // what lies ahead stays a surprise, except for the next step and the last
                string name = have || r == rank + 1 || r == Profile.Ranks - 1 ? Profile.Title(r) : "?";
                var m = Miracles.At(r);
                var row = Row(new UIIcon(have ? "check" : "dotEmpty", 14) { Tint = have ? new Color(0.6f, 0.95f, 0.55f) : new Color(1, 1, 1, 0.4f) }, L("  " + name, have ? "small" : "tiny"), Spacer());
                if (m.HasValue) row.Add(new UIIcon(have || r == rank + 1 ? m.Value.icon : "lock", 18));
                row.Add(L("  " + N(Profile.PointsFor(r)), "tiny", "whole"));
                b.Add(row);
            }
        }

        void ShowGift()
        {
            if (Profile.Data.giftTaken) return;
            var dim = Modal("Today's gift", out var b, null, 460);
            int day = Today.GiftDay;
            var row = Div("gift-row");
            for (int i = 1; i <= 7; i++)
            {
                var pip = Div("gift-day");
                pip.EnableInClassList("gift-past", i < day); pip.EnableInClassList("gift-now", i == day); pip.EnableInClassList("gift-big", i == 7);
                pip.Add(L("Day " + i, "tiny"));
                pip.Add(i < day ? new UIIcon("check", 18) { Tint = new Color(0.6f, 0.95f, 0.55f) } : new UIIcon("gift", i == 7 ? 28 : i == day ? 25 : 19) { Tint = i == 7 ? new Color(1f, 0.78f, 0.25f) : i == day ? Color.white : new Color(1, 1, 1, 0.7f) });
                pip.Add(L("+" + N(Today.GiftOf(i)), "gift-n"));
                row.Add(pip);
            }
            b.Add(row);
            b.Add(L($"+{N(Today.GiftPoints)} mischief, full energy and a miracle to spend.", "small"));
            b.Add(Btn("Take it", () => { CloseModal(dim); TakeGift(1); }, "btn-primary"));
            Offer(b, Placements.DoubleGift, "Double the mischief  (watch ad)", () => Rewarded(Placements.DoubleGift, () => { CloseModal(dim); TakeGift(2); }));
            b.Add(L("There is one every day. Miss a day and it simply waits for you.", "tiny"));
        }

        void TakeGift(int times)
        {
            var d = Profile.Data;
            if (d.giftTaken) return;
            d.giftTaken = true;
            Profile.Touch();
            Treat("TODAY'S GIFT", Today.GiftPoints * times);
        }

        void OpenChest()
        {
            if (!Today.ChestReady) return;
            Profile.Data.chestTaken = true;
            Profile.Touch();
            Treat("TODAY'S CHEST", Today.ChestPoints);
        }

        void Treat(string what, int points)
        {
            S.Score.Give(points);
            S.Score.Charge(1);
            if (S.World != null && !S.Timeline.Scenario.isChallenge) S.GrantEnergy(S.World.Scenario.maxEnergy, quiet: true);     // the card about the new rank says so
            Profile.Save();
            Audio?.Ui("coins");
            Soon("treat", Weight.Treat, 2.6f, 20f, () => { SmallBanner(what, $"+{N(points)} mischief", "Full energy, and a miracle is ready."); S.View?.Celebrate(Rig.Target); return _bannerEl; });
        }

        /// <summary>One of the village's goals is done.</summary>
        void GoalDone(string text)
        {
            int points = Profile.Prize(200);
            S.Score.Give(points);
            Audio?.Ui("codex");
            Soon("goal " + text, Weight.Goal, 2.8f, 60f, () => SlimCard("GOAL REACHED", text, "+" + N(points), "news-goal", 2.8f));
        }

        // ------------------------------------------------------------------ coming back

        void WelcomeBack(double hoursAway)
        {
            Today.Roll();
            if (!S.World.Mischief) return;   // in a challenge there is nothing to push and nothing to be given
            var d = Profile.Data;
            if (!d.guided && S.Timelines.Count == 1 && Opening.WorthBeginningAgain(S.Timeline))
            {
                // they left in the middle of their very first prank
                S.NewGame(S.Timeline.Scenario, S.Timeline.Seed, true, S.Place);
                return;
            }
            bool before = !d.guided && Opening.FromBefore(S.Timeline), news = before || (d.guided && !d.hands);
            LessonLearned();
            if (news)
            {
                Modal("New in Thistlewick", out var b, GiftLater, 480);
                void Item(string icon, string title, string text)
                {
                    var words = new VisualElement(); words.style.flexShrink = 1; words.style.marginLeft = 12;
                    words.Add(L(title, "news-title")); words.Add(L(text, "small"));
                    var row = Row(new UIIcon(icon, 38), words); row.style.marginTop = 8; row.style.flexShrink = 0;
                    b.Add(row);
                }
                Item("nudge", "Grab things", "Pebbles, barrels, melons, the washing, even the beehive. Hold, push, and let go with a flick.");
                Item("bell", "Pull, swing and shove", "The bell rope, the goat gate, the hay cart. The goats run after your finger.");
                Item("gust", "Wind, light and crow", "Swipe the wind. Lead people about with the light. Carry the crow over somebody's head.");
                if (before) Item("wish", "Miracles, wishes and a daily gift", "Trouble fills the bar on the right. Then make it rain frogs.");
                else Item("frog", "Miracles", "They follow your finger now. Lead the rain of frogs, the dance or the whole herd about.");
                var go = Btn("Let's go", () => { CloseAllModals(); GiftLater(); }, "btn-primary");
                go.style.marginTop = 12;
                b.Add(go);
                return;
            }
            if (!d.giftTaken) ShowGift();
        }

        /// <summary>One page at a time: today's present waits until they have played for a while. (Meanwhile the dot by their rank tells of it.)</summary>
        void GiftLater() { _giftDue = !Profile.Data.giftTaken; _giftFrom = Time.unscaledTime + 45; }

        // ------------------------------------------------------------------ the first prank

        enum Lesson { None, Pebble, Watching, Grab, Trying, Miracle, MiracleWatching, Last }
        Lesson _lesson;
        float _lessonAt;
        VisualElement _lessonCard;
        Label _lessonText;
        UIIcon _arrow;
        int _lessonOther;       // how often they did something else than what the card asks for
        int _lessonHits;        // how often what they threw has hit somebody or something
        bool _lessonDid;        // something has come of what they did, in this lesson or an earlier one
        int _lessonMisses;      // how often the first pebble went past everything
        bool _lessonTapped;     // they have only tapped it
        float _lessonQuiet;     // when the last of what they set off was over
        Vec2 _lessonPlace;      // where the pebble lay to begin with
        Prop _lessonProp;       // what the card talks about

        /// <summary>
        /// Somebody's first game starts with their own finger on a pebble. The village holds its breath at a moment when
        /// knocking the barrels over is sure to go well, and there is nothing else on the screen to tap.
        /// </summary>
        void LessonFor()
        {
            EndLesson();
            _lessonDid = false; _lessonMisses = 0;
            if (S.Mode != SessionMode.Playing) return;
            if (S.World.Mischief && S.FirstPrank >= 0 && !Profile.Data.guided) StartLesson(Lesson.Pebble);
        }

        void StartLesson(Lesson l)
        {
            _lesson = l;
            _lessonAt = _lessonQuiet = Time.unscaledTime;
            _lessonTapped = false;
            _lessonOther = _lessonHits = 0;
            S.FirstPush = l == Lesson.Pebble;
            _fairBy = 0;
            _lessonCard?.RemoveFromHierarchy(); _lessonCard = null; _lessonText = null;
            ClosePick();
            if (_inspector.style.display == DisplayStyle.Flex) CloseInspector();   // one thing at a time
            _hud.EnableInClassList("lesson", l == Lesson.Pebble || l == Lesson.Watching || l == Lesson.Grab || l == Lesson.Trying);
            switch (l)
            {
                case Lesson.Pebble:
                {
                    _lessonProp = PebbleBy(S.World.GetProp(S.FirstPrank));
                    _lessonPlace = _lessonProp.pos;
                    S.HoldsBreath = true;
                    FirstPicture(0.01f);
                    Card("You are the god of accidents.", PushIt, null, 40);
                    break;
                }
                case Lesson.Grab:
                {
                    // something else that is loose, where people are
                    _lessonProp = BestToy();
                    if (_lessonProp != null) LookAt(TerrainBuilder.Ground(_lessonProp.pos), 36, 1.3f, 0.12f);
                    Card(_lessonDid ? "That was you." : "Everything here is loose.", (_lessonDid ? "Nobody will ever know. " : "") + GrabIt(_lessonProp), "Next", 40, () => StartLesson(Lesson.Miracle));
                    break;
                }
                case Lesson.Miracle:
                {
                    S.Score.Charge(1);
                    _favourite = PowerType.FrogRain;   // whatever a good first prank may have opened already
                    // The first day is fair day, and after lunch the whole village goes to the green. Time flies until they are
                    // there; then it stands still: nobody has to hurry, and the crowd doesn't wander off behind a roof.
                    _fairBy = FairIsOn && !AtTheFair ? S.World.Time + 100 * SimTime.Minute : 0;
                    S.SetSpeed(_fairBy > 0 ? 3 : 0);
                    LookAt(CrowdPlace(), 40, 1.3f, 0);
                    Rig.Follow = CrowdPlace;           // people walk on while somebody is reading
                    Card("Trouble makes miracles.", TapFrog, null, -1);
                    break;
                }
                case Lesson.Last:
                    LessonLearned();     // nothing is left to learn: from here on this is their village, whether or not they press the button
                    LookHome(1.6f);
                    Card("You have a gift for this.", "People will ask you for things. Goals and tasks are at the top left. And there is a present for you every day.", "Play", 214, FinishLesson);
                    break;
            }
        }

        const string PushIt = "Put your finger on the pebble, and push it into those barrels.", TapFrog = "Every mishap fills the bar. This one is on the house: tap the frog.";

        static string GrabIt(Prop p) => p == null ? "Everything loose is yours to grab." : p.type switch
        {
            PropType.MelonStall => p.state != 0 ? "Now hold one of the melons, and let go over somebody's head." : "Now hold a melon, drag it away, and let go over somebody's head.",
            PropType.Laundry => "Now hold a bedsheet, pull it off the line, and let go over somebody's head.",
            PropType.ShopSign => "Now hold the shop sign, pull it off, and throw it.",
            PropType.Beehive => "Now hold the beehive, and carry it to where the people are.",
            PropType.GoatGate => "Now hold the goat gate, and swing it open. The goats run after your finger.",
            _ => p.state != 0 ? "Now hold one of the barrels, and roll it at somebody." : "Now hold a barrel, pull it off the stack, and roll it at somebody.",
        };

        /// <summary>
        /// The pebble, the barrels it is meant for, the well they will roll to, and a house or two behind: the first picture
        /// anybody sees of the village.
        /// </summary>
        void FirstPicture(float seconds)
        {
            var at = TerrainBuilder.Ground(S.World.GetProp(S.FirstPrank).pos) + new Vector3(3.5f, 0, -2.6f);
            var (yaw, pitch) = Rig.Clearest(at, 43, 180, 43);
            Rig.FocusOn(Rig.Above(at, 43, yaw, pitch, 0.08f), 43, GameSettings.ReduceMotion ? 0.01f : seconds, yaw, pitch);
        }

        /// <summary>The pebble that lies closest to something.</summary>
        Prop PebbleBy(Prop to)
        {
            Prop best = null;
            foreach (var p in S.World.Props) if (p.type == PropType.Pebble && p.active && (best == null || Vec2.Distance(p.pos, to.pos) < Vec2.Distance(best.pos, to.pos))) best = p;
            return best;
        }

        /// <summary>Something loose with people close by, and something they haven't had in the hand yet if there is any.</summary>
        Prop BestToy()
        {
            Prop best = null; int most = 0;
            foreach (var p in S.World.Props)
            {
                if (!World.IsToy(p.type) || World.Gathers(p.type) || !S.World.CanLift(p)) continue;
                int n = 0;
                foreach (var c in S.World.Citizens) if (S.World.IsAwakeOutside(c) && Vec2.Distance(S.World.PositionNow(c), p.pos) < 15) n++;
                if (n == 0) continue;
                if ((S.Hand.Kinds & (1 << (int)p.type)) == 0) n += 4;
                if (n > most) { most = n; best = p; }
            }
            return best;
        }

        Vector3 _crowdAt;
        float _crowdNext;
        long _fairBy;           // time flies until everybody is at the fair, but not beyond this

        bool FairIsOn => S.World.IsTownDay(TownKind.Fair) && SimTime.HourOfDay(S.World.Time) < 16.4;
        Vec2 FairGround => S.World.Nav.Node(S.World.Nav["Green"]).pos;

        bool AtTheFair
        {
            get
            {
                int n = 0;
                foreach (var c in S.World.Citizens) if (c.IsActive && S.World.IsAwakeOutside(c) && Vec2.Distance(S.World.PositionAt(c, S.DisplayTime), FairGround) < 14f) n++;
                return n >= 15;
            }
        }

        /// <summary>Where most people are together right now, rather in the village than out in the woods.</summary>
        Vector3 CrowdPlace()
        {
            if (_fairBy > 0) return _crowdAt = TerrainBuilder.Ground(FairGround);
            if (Time.unscaledTime < _crowdNext) return _crowdAt;
            _crowdNext = Time.unscaledTime + 1.2f;
            var w = S.World;
            var all = new List<Vec2>();
            foreach (var c in w.Citizens) if (c.IsActive && w.IsAwakeOutside(c)) all.Add(w.PositionAt(c, S.DisplayTime));
            float best = 0; var old = _crowdAt;
            foreach (var a in all)
            {
                float n = 0, x = 0, z = 0;
                foreach (var b in all) if (Vec2.Distance(a, b) < 9f) { n++; x += b.x; z += b.z; }
                var mid = TerrainBuilder.Ground(new Vec2(x / n, z / n));
                if (mid.x * mid.x + mid.z * mid.z > 48 * 48) n *= 0.4f;
                if ((mid - old).sqrMagnitude < 150f) n += 1.5f;   // no hopping about between two that are as good
                if (n > best) { best = n; _crowdAt = mid; }
            }
            return _crowdAt;
        }

        /// <summary>The camera goes there from a side on which no house is in the way. <paramref name="up"/>: see CameraRig.Above.</summary>
        void LookAt(Vector3 at, float distance, float seconds, float up)
        {
            var (yaw, pitch) = Rig.Clearest(at, distance, Rig.Yaw, 42);
            Rig.FocusOn(Rig.Above(at, distance, yaw, pitch, up), distance, GameSettings.ReduceMotion ? 0.01f : seconds, yaw, pitch);
        }

        /// <summary>The square with its well, where every day begins.</summary>
        void LookHome(float seconds)
        {
            Rig.Follow = null;
            LookAt(TerrainBuilder.Ground(new Vec2(-0.5f, 2.5f)), _root.ClassListContains("portrait") ? 54 : 46, seconds, 0);
        }

        /// <param name="bottom">How far up from the bottom; less than nothing: at the top, because what is needed next is at the bottom.</param>
        void Card(string title, string text, string button, float bottom, Action then = null)
        {
            var c = Panel("lesson-card");
            bool upright = _root.ClassListContains("portrait");
            if (bottom < 0) { c.style.top = upright ? 122 : 78; c.AddToClassList("lesson-top"); } else c.style.bottom = upright ? bottom : Mathf.Min(bottom, 118);
            c.Add(L(title, "h1"));
            _lessonText = L(text, "lesson-text");
            c.Add(_lessonText);
            var row = Row(Spacer());
            if (_lesson != Lesson.Last) row.Insert(0, Btn("Skip", () => { LessonLearned(); EndLesson(); if (S.SpeedIndex == 0) S.SetSpeed(1); }, "btn-ghost"));
            if (button != null) row.Add(Btn(button, then, "btn-primary"));
            c.Add(row);
            _bannerLayer.Add(c);
            _arrow.BringToFront();
            _lessonCard = c;
            PopIn(c, 0.4f);
        }

        void LessonLearned()
        {
            Profile.Data.guided = Profile.Data.hands = true;
            Profile.Touch(); Profile.Save();
            GameSettings.TutorialDone = true;
        }

        void FinishLesson()
        {
            EndLesson();
            GiftLater();
        }

        /// <summary>They would rather play than read on. The introduction steps aside, and the gift comes once nothing is going on.</summary>
        void LeaveLesson()
        {
            LessonLearned();
            EndLesson();
            if (S.SpeedIndex == 0) S.SetSpeed(1);
            _giftDue = true;
            _giftFrom = Time.unscaledTime + 6;
        }

        void EndLesson()
        {
            if (_fairBy > 0 && S.SpeedIndex == 3) S.SetSpeed(1);
            _fairBy = 0;
            S.HoldsBreath = S.FirstPush = false;
            _lesson = Lesson.None;
            _lessonCard?.RemoveFromHierarchy(); _lessonCard = null; _lessonText = null;
            _hud.RemoveFromClassList("lesson");
            Show(_arrow, false);
        }

        void LessonActed(PowerResult r, PlayerInput i)
        {
            if (!r.ok || _lesson == Lesson.None) return;
            if (_lesson == Lesson.Miracle && World.IsMiracle(i.power)) { StartLesson(Lesson.MiracleWatching); S.SetSpeed(1); }
            else if (_lesson == Lesson.Miracle) { _fairBy = 0; S.SetSpeed(1); if (++_lessonOther > 1) LeaveLesson(); }   // time stood still for the card, not for them
            else if (_lesson == Lesson.Last) LeaveLesson();
        }

        /// <summary>They have got hold of something: better than reading about it.</summary>
        void LessonTook(Prop p)
        {
            if (_lesson == Lesson.Pebble)
            {
                if (p.type == PropType.Pebble) { if (p != _lessonProp) { _lessonProp = p; _lessonPlace = p.pos; } _lessonTapped = false; return; }
                // they have taken something else: just as good a beginning
                S.HoldsBreath = false; S.SetSpeed(1); S.View.Wake();
                StartLesson(Lesson.Watching);
            }
            else if (_lesson == Lesson.Grab) { StartLesson(Lesson.Trying); _lessonProp = p; }
            else if (_lesson == Lesson.Miracle) { _fairBy = 0; if (++_lessonOther > 1) LeaveLesson(); }
            else if (_lesson == Lesson.Last) LeaveLesson();
        }

        void LessonHit(Prop p, int citizen, int hits)
        {
            _lessonHits++;
            _lessonDid = true;
            // (Time goes on by itself: see GameSession.Handle. With somebody bowled over on the way to them, the barrels are still to come.)
            if (_lesson == Lesson.Pebble && citizen < 0) StartLesson(Lesson.Watching);
        }

        void TickLesson()
        {
            if (_lesson == Lesson.None) return;
            if (!Playing || _modal.childCount > 0 || _timelineOpen) { Show(_arrow, false); if (_lessonCard != null) Show(_lessonCard, false); if (!Playing) EndLesson(); return; }
            if (_lessonCard != null) Show(_lessonCard, true);
            float now = Time.unscaledTime, t = now - _lessonAt;
            if (S.Hand.Busy || (S.Score.Combo > 0 && t < 40)) _lessonQuiet = now;
            float quiet = now - _lessonQuiet;
            if (_lesson == Lesson.Watching || _lesson == Lesson.Trying || _lesson == Lesson.MiracleWatching)
            {
                // (whoever is busy throwing things is left to it for a while)
                if (_lesson == Lesson.Trying ? t > 9f && quiet > 2.5f : t > 5f && quiet > 0.8f)
                    StartLesson(_lesson == Lesson.Watching ? Lesson.Grab : _lesson == Lesson.Trying ? Lesson.Miracle : Lesson.Last);
            }
            else if (_lesson == Lesson.Pebble && quiet > 0.9f)
            {
                // they have let go. Did it hit anybody? Then that was that. It went past? There it is again, and nothing has happened.
                if (_lessonHits > 0) StartLesson(Lesson.Watching);
                else if (Vec2.Distance(_lessonProp.pos, _lessonPlace) > 1.2f)
                {
                    S.Hand.Return(_lessonProp, _lessonPlace);
                    _lessonMisses++;
                    _lessonQuiet = now;
                    FirstPicture(0.9f);
                }
            }
            // the bouncing arrow
            Vector2? tip = null;
            if (_lesson == Lesson.Pebble)
            {
                // first to the pebble, and once it is in the hand, to where it should go
                var barrels = S.World.GetProp(S.FirstPrank);
                bool holding = S.Hand.Held != null;
                if (_lessonText != null)
                    _lessonText.text = _lessonHits > 0 ? holding ? "Got one! Now into the barrels!" : "Got one!"
                        : holding || S.Hand.Busy ? "That's it. Into the barrels!"
                        : _lessonTapped ? "Hold the pebble with your finger and drag it. It rolls along."
                        : _lessonMisses > 0 ? "Nearly! Once more: push the pebble into those barrels."
                        : t > 14f ? "Hold the pebble with your finger and drag it. It rolls along." : PushIt;
                if (_lessonCard != null) _lessonCard.EnableInClassList("lesson-aside", holding || S.Hand.Busy || _lessonHits > 0);
                if (holding && barrels != null) tip = OnLayer(_bannerLayer, TerrainBuilder.Ground(barrels.pos) + Vector3.up * (ToyView.Lift(barrels.type) + 1.8f));
                else if (!S.Hand.Busy && _lessonHits == 0 && _lessonProp != null) tip = OnLayer(_bannerLayer, TerrainBuilder.Ground(_lessonProp.pos) + Vector3.up * 0.9f);
            }
            else if (_lesson == Lesson.Grab && _lessonProp != null) tip = OnLayer(_bannerLayer, TerrainBuilder.Ground(_lessonProp.pos) + Vector3.up * (ToyView.Lift(_lessonProp.type) + 1.2f));
            else if (_lesson == Lesson.Miracle)
            {
                if (_fairBy > 0 && (S.World.Time >= _fairBy || t > 6f || AtTheFair)) { _fairBy = 0; S.SetSpeed(0); }
                bool aiming = PC.Active == PowerType.FrogRain;
                if (_lessonText != null) _lessonText.text = aiming ? FairIsOn ? "The whole village is at the fair. Hold your finger down among them, and lead the rain about." : "Now hold your finger down where the people are, and lead the rain about." : TapFrog;
                if (aiming) tip = OnLayer(_bannerLayer, CrowdPlace() + Vector3.up * 2.4f);
                else if (!PC.Active.HasValue) { var r = _miracle.worldBound; if (r.width > 1) tip = new Vector2(r.center.x, r.yMin) - _bannerLayer.worldBound.position; }
            }
            Show(_arrow, tip.HasValue);
            if (tip.HasValue) _arrow.style.translate = new Translate(tip.Value.x - 32, tip.Value.y - 70 - (GameSettings.ReduceMotion ? 0 : Mathf.Abs(Mathf.Sin(Time.unscaledTime * 4f)) * 16f));
        }
    }
}
