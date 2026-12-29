using System;
using GOA.Services;
using GOA.Sim;
using UnityEngine;
using UnityEngine.UIElements;

namespace GOA.Game
{
    /// <summary>
    /// A round against the clock: the clock, the points and the stars at the top of the screen, the card while the village
    /// waits for the first prank, the pause page and the page at the end. The rules are in <see cref="RushRound"/>.
    /// </summary>
    public sealed partial class UIRoot
    {
        static readonly Color Gold = new Color(1f, 0.82f, 0.4f);

        VisualElement _rush, _rushFill, _rushCard;
        Label _rushClock, _rushMore, _rushPoints, _rushBest, _shout;
        readonly UIIcon[] _rushStars = new UIIcon[3];
        int _rushSeconds, _rushHave, _rushBeaten;
        long _rushText;
        float _rushShown, _rushBeat = -9, _rushMoreAt = -9, _shoutAt = -9;
        Rush.Booked _booked;
        RushRound _told;        // the round that the page at the end was up for last
        int _toldPoints;
        int _rounds;            // played to their end since the player came here

        void BuildRush()
        {
            _rush = Div("rush-bar");
            var pause = IconBtn("pause", ShowPause, "Pause  (Space)", 18, "pbtn", "rush-pause");
            _rushClock = L("", "rush-clock"); _rushMore = L("", "rush-more");
            var clock = Div("rush-time"); clock.Add(_rushClock); clock.Add(_rushMore);
            _rushPoints = L("", "rush-points"); _rushBest = L("", "rush-best");
            var made = Div("rush-made"); made.Add(_rushPoints); made.Add(_rushBest);
            _rush.Add(RowOf("rush-row", pause, clock, made));
            var track = Div("rush-track"); _rushFill = Div("rush-fill"); track.Add(_rushFill);
            for (int i = 0; i < 3; i++)
            {
                _rushStars[i] = new UIIcon("starEmpty", 26) { Tint = Gold };
                _rushStars[i].AddToClassList("rush-star");
                _rushStars[i].style.left = new Length(i == 0 ? 0 : i == 1 ? Rush.SecondStar * 100 : 100, LengthUnit.Percent);
                track.Add(_rushStars[i]);
            }
            _rush.Add(track);
            _rush.Query<VisualElement>().ForEach(v => { if (v != _rush && v != pause) v.pickingMode = PickingMode.Ignore; });
            _hud.Add(_rush);

            _rushCard = Div("rush-card"); _rushCard.pickingMode = PickingMode.Ignore;    // whatever lies behind it can be pushed
            _hud.Add(_rushCard);
            _shout = L("", "rush-shout"); _shout.pickingMode = PickingMode.Ignore; _shout.usageHints = UsageHints.DynamicTransform;
            _bannerLayer.Add(_shout);
            Show(_rush, false); Show(_rushCard, false); Show(_shout, false);

            S.OnSeconds += n => { _rushMore.text = $"+{n} s"; _rushMoreAt = Time.unscaledTime; Audio?.Ui("pop"); };
            S.OnTimeUp += () => { PC.Select(null); RefreshPowers(); _shout.text = "TIME!"; _shoutAt = Time.unscaledTime; Audio?.Ui("gong"); };
            S.OnRoundOver += ShowRushEnd;
            // the page has gone into the background: nobody comes back to a clock that is already running
            S.OnAway += () => { if (Playing && S.Round != null && !S.Round.Waiting && _modal.childCount == 0) ShowPause(); };
        }

        /// <summary>From the title or the morning paper: the player has come for a round.</summary>
        void ToRush()
        {
            CloseAllModals();
            Audio?.Ui("begin");
            _rounds = 0;
            S.StartRush();
        }

        /// <summary>A round stands ready, or goes on after an advertisement.</summary>
        void RushReady()
        {
            var r = S.Round;
            _rushSeconds = -1; _rushText = -1; _rushShown = r.Points; _rushHave = r.Stars; _rushBeaten = Beaten(r);
            _rushMoreAt = _shoutAt = _rushBeat = -9;
            for (int i = 0; i < 3; i++) _rushStars[i].Set(i < _rushHave ? "star" : "starEmpty");
            _rushBest.text = _rushBeaten > 0 ? BeatenText : r.TodayBefore > 0 ? "Best today " + N(r.TodayBefore) : r.EverBefore > 0 ? "Best ever " + N(r.EverBefore) : "";
            _rushBest.EnableInClassList("rush-new", _rushBeaten > 0);

            bool first = Profile.Data.rushRounds == 0;
            _rushCard.Clear();
            _rushCard.Add(L(r.MoreTaken ? $"{RushRound.More:0} SECONDS MORE" : r.TodayBefore > 0 ? "ONCE MORE" : "TODAY'S RUSH", "news-kicker"));
            _rushCard.Add(L(r.MoreTaken ? "The clock starts with your next prank." : first ? $"{RushRound.Length:0} seconds, and everything is ready. How much trouble can you make?"
                : "The clock starts with your first prank.", "rush-say"));
            if (first && !r.MoreTaken) _rushCard.Add(L("Tap a gold number. That starts the clock.", "small"));
            var miracle = Miracles.Of(r.Village.miracle);
            var three = Row(); for (int i = 0; i < 3; i++) three.Add(new UIIcon("star", 15) { Tint = Gold });
            _rushCard.Add(RowOf("rush-aims", RowOf("rush-aim", three, L(N(r.Village.par), "rush-aim-text")), RowOf("rush-aim", new UIIcon(miracle.icon, 22), L(miracle.name, "rush-aim-text"))));
            _rushCard.Query<VisualElement>().ForEach(v => v.pickingMode = PickingMode.Ignore);
            PopIn(_rushCard, 0.35f);
        }

        /// <summary>2 when this round is the best ever, 1 when it is the best of the day, as soon as there was one to beat.</summary>
        static int Beaten(RushRound r) => r.EverBefore > 0 && r.Points > r.EverBefore ? 2 : r.TodayBefore > 0 && r.Points > r.TodayBefore ? 1 : 0;
        string BeatenText => _rushBeaten == 2 ? "Best ever!" : "New best today!";

        /// <summary>Every frame.</summary>
        void TickRush()
        {
            var r = S.Round;
            Show(_rush, r != null);
            Show(_rushCard, r != null && r.Waiting && Playing);
            float now = Time.unscaledTime;
            float shouting = now - _shoutAt;
            Show(_shout, r != null && shouting < 1.7f && _modal.childCount == 0);
            if (r == null) return;
            bool still = GameSettings.ReduceMotion;
            if (shouting < 1.7f)
            {
                float s = still ? 1 : shouting < 0.13f ? Mathf.Lerp(0.3f, 1.25f, shouting / 0.13f) : 1 + 0.25f * Mathf.Exp(-(shouting - 0.13f) * 11f);
                _shout.style.scale = new Scale(new Vector3(s, s, 1));
                _shout.style.opacity = Mathf.Clamp01((1.7f - shouting) * 3f);
            }

            int seconds = Mathf.CeilToInt(r.Left(S.DisplayTime) - 0.001f);
            if (seconds != _rushSeconds)
            {
                bool late = seconds <= 10 && !r.Waiting;
                if (late && seconds > 0 && seconds < _rushSeconds) { Audio?.Ui("tick"); _rushBeat = now; }
                _rushSeconds = seconds;
                _rushClock.text = seconds.ToString();
                _rushClock.EnableInClassList("rush-late", late);
            }
            float beat = still ? 1 : 1 + 0.28f * Mathf.Exp(-(now - _rushBeat) * 7f);
            _rushClock.style.scale = new Scale(new Vector3(beat, beat, 1));
            // a second that a run has bought rises from the clock
            float t = (now - _rushMoreAt) / 1.3f;
            _rushMore.style.opacity = t < 1 ? Mathf.Min(1, (1 - t) * 2.5f) : 0;
            if (t < 1) _rushMore.style.translate = new Translate(0, still ? 0 : -14f * t);

            int points = r.Points;
            if (_rushShown > points) _rushShown = points;
            _rushShown = Mathf.MoveTowards(_rushShown, points, Mathf.Max(300f, (points - _rushShown) * 5f) * Time.unscaledDeltaTime);
            long shown = (long)Mathf.Round(_rushShown);
            if (shown != _rushText) { _rushText = shown; _rushPoints.text = N(shown); }
            _rushFill.style.width = new Length(Mathf.Clamp01(points / (float)Mathf.Max(1, r.Village.par)) * 100, LengthUnit.Percent);
            int stars = r.Stars;
            if (stars > _rushHave)
            {
                for (int i = _rushHave; i < stars; i++) { _rushStars[i].Set("star"); PopIn(_rushStars[i], 0.6f); }
                if (stars > 1) Audio?.Ui("codex");
                _rushHave = stars;
            }
            int beaten = Beaten(r);
            if (beaten > _rushBeaten)
            {
                _rushBeaten = beaten;
                _rushBest.text = BeatenText;
                _rushBest.AddToClassList("rush-new");
                PopIn(_rushBest, 0.5f);
                Audio?.Ui("charged");
            }

            if (S.Mode != SessionMode.Results) return;
            TickRushEnd(now);
            // whatever has closed the page at the end (a village that could not be loaded, say): there is nothing to do without it
            if (_modal.childCount == 0 && _adLayer.childCount == 0 && _veil == null && !S.Busy) ShowRushEnd(_booked);
        }

        void ShowRushPause()
        {
            var r = S.Round;
            if (r.TimeUp || S.Mode != SessionMode.Playing) return;      // it is over in a moment anyway
            bool lying = _root.ClassListContains("compact") && !_root.ClassListContains("portrait");
            var dim = Modal("Paused", out var b, null, lying ? 640 : 420);
            b.AddToClassList("pause-grid");
            b.Add(Btn("Go on", () => CloseModal(dim), "btn-primary"));
            b.Add(Btn("Start over", () => { CloseAllModals(); S.StartRush(); }, "btn-ghost"));
            if (S.HasSave) b.Add(Btn("My village", () => GoOnWith(null), "btn-ghost"));
            b.Add(Btn("Settings", ShowSettings, "btn-ghost"));     // on top of this page, so that the clock doesn't start when it is closed
            b.Add(Btn("Main menu", RushToMenu, "btn-ghost"));
            b.Add(L("The clock stands still. A round that is left early counts for nothing.", "small"));
        }

        // ------------------------------------------------------------------ the page at the end

        readonly UIIcon[] _endStars = new UIIcon[3];
        Label _endPoints, _endWord;
        int _endHave, _endOf;
        long _endText;
        float _endAt, _endUp;
        bool _endWon, _endQuiet;

        /// <summary>What the round came to. Nothing on it has to be waited for: the buttons work while the points still count up.</summary>
        void ShowRushEnd(Rush.Booked booked)
        {
            var r = S.Round;
            if (_told != r) _rounds++;
            _endQuiet = _told == r && _toldPoints == r.Points;      // the same page once more
            _told = r; _toldPoints = r.Points;
            _booked = booked;
            int stars = r.Stars;
            var dim = Modal(stars == 3 ? "Utter mayhem!" : stars == 2 ? "Proper mischief!" : stars == 1 ? "A good start" : "Not a soul noticed", out var b, LeaveRush);
            var page = dim.Q(className: "modal");
            page.style.width = StyleKeyword.Null; page.AddToClassList("rush-page");     // as wide as the phone is held just now
            b.AddToClassList("rush-body");

            var sum = Div("rush-sum");
            var row = Div("rush-stars");
            for (int i = 0; i < 3; i++) row.Add(_endStars[i] = new UIIcon("starEmpty", i == 1 ? 58 : 48) { Tint = Gold });
            sum.Add(row);
            _endPoints = L("0", "rush-total"); sum.Add(_endPoints);
            _endWon = booked.bestEver || booked.bestToday && r.TodayBefore > 0;
            _endWord = L(booked.bestEver ? "Your best ever!" : _endWon ? "New best today!"
                : r.TodayBefore > 0 ? $"Best today {N(Profile.Data.rushToday)}  ·  best ever {N(Profile.Data.rushBest)}"
                : r.EverBefore > 0 ? "Best ever " + N(r.EverBefore) : "Now beat that.", _endWon ? "rush-won" : "small");
            sum.Add(_endWord);
            // what is missing says more than what it takes: that is what somebody plays once more for
            sum.Add(L(stars == 3 ? "Another village is waiting tomorrow." : stars == 0 ? "A gold number says how many people a push would catch."
                : $"{N(Rush.Need(stars + 1, r.Village.par) - r.Points)} more for {(stars == 2 ? "three" : "two")} stars", "small", "gold"));
            b.Add(sum);

            var facts = Div("rush-facts");
            void Line(string what, string n) => facts.Add(Row(L(what, "small"), Spacer(), L(n, "small", "gold", "whole")));
            Line("Villagers toppled", N(r.Sheet.toppled)); Line("Longest run", N(r.Sheet.bestCombo)); Line("Miracles worked", N(r.Sheet.miracles));
            Line(booked.full ? "For your rank  (all there is today)" : "For your rank", "+" + N(r.Gained));
            var track = Div("rank-track"); var fill = Div("rank-fill"); fill.style.width = new Length(Profile.RankProgress * 100, LengthUnit.Percent); track.Add(fill);
            facts.Add(track);
            int rank = Profile.Rank;
            if (rank > _rankShown)
            {
                facts.Add(L("You are now " + Profile.Title(rank) + ".", "rush-rank"));
                for (int k = _rankShown + 1; k <= rank; k++)
                    if (Miracles.At(k) is { } m) { facts.Add(Row(new UIIcon(m.icon, 26), L("  New miracle in your village: " + m.name, "small"))); _favourite = m.power; }
                _rankShown = rank;
            }
            // (a first round can bring ten of them)
            int finds = r.Finds.Count, named = finds > 4 ? 3 : finds;
            if (finds > 0) facts.Add(L("New in the codex: " + string.Join(", ", r.Finds.GetRange(0, named)) + (finds > named ? $" and {finds - named} more" : ""), "small"));
            b.Add(facts);

            // a finger that was still busy with the village when the page came up presses nothing here
            Action Awake(Action go) => () => { if (Time.unscaledTime > _endUp + 0.35f) go(); };
            Button Late(string text, Action go, params string[] classes) => Btn(text, Awake(go), classes);
            var buttons = Div("rush-buttons");
            buttons.Add(Late("Again", RushAgain, "btn-primary", "rush-again"));
            if (r.CanHaveMore)
                Offer(buttons, Placements.RushSeconds, $"+{RushRound.More:0} seconds  (watch ad)", Awake(() => Rewarded(Placements.RushSeconds, () => { CloseAllModals(); S.MoreTime(); RushReady(); })), "rush-ad");
            if (S.HasSave) buttons.Add(Late("My village", LeaveRush, "btn-ghost"));
            buttons.Add(Late("Main menu", RushToMenu, "btn-ghost"));
            page.Add(buttons);

            _endHave = 0; _endOf = stars; _endText = -1;
            _endAt = _endUp = Time.unscaledTime;
            if (_endQuiet || GameSettings.ReduceMotion) _endAt -= 10;
            if (r.Points > 0 && !_endQuiet) Audio?.Ui("coins");
        }

        /// <summary>The points count up, and the stars come one after the other.</summary>
        void TickRushEnd(float now)
        {
            if (_endPoints == null || _endPoints.panel == null) return;
            float t = now - _endAt;
            float u = Mathf.Clamp01((t - 0.15f) / 1.15f);
            long n = (long)(S.Round.Points * (1 - Mathf.Pow(1 - u, 3)));
            if (n != _endText) { _endText = n; _endPoints.text = N(n); }
            while (_endHave < _endOf && t > 0.45f + _endHave * 0.38f)
            {
                _endStars[_endHave].Set("star");
                PopIn(_endStars[_endHave], 0.6f);
                _endHave++;
                if (_endQuiet) continue;
                Audio?.Combo(_endHave * 3);
                if (_endHave < _endOf) continue;
                if (_endWon) { PopIn(_endWord, 0.6f); Audio?.Ui("rank"); }
                else if (_endOf == 3) Audio?.Ui("tada");
            }
        }

        /// <summary>
        /// Straight into the next round. If a break with an advertisement is due, this is the place for it, but not before
        /// somebody has played a couple of rounds, and never after one that they have watched an advertisement for.
        /// </summary>
        void RushAgain()
        {
            void Go() { CloseAllModals(); S.StartRush(); }
            if (_rounds < 2 || S.Round.MoreTaken || !Svc.Ads.TryShowInterstitial(Placements.RushAgain, _ => Go())) Go();
        }

        /// <summary>Home, to the village the player lives in.</summary>
        void LeaveRush() { if (S.HasSave) GoOnWith(null); else RushToMenu(); }

        void RushToMenu() { bool watched = S.Round != null && S.Round.MoreTaken; CloseAllModals(); S.ReturnToMenu(!watched); }
    }
}
