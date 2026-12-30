using System;
using System.Collections.Generic;
using GOA.Sim;
using UnityEngine;
using UnityEngine.UIElements;

namespace GOA.Game
{
    /// <summary>
    /// One thing at a time. Whatever wants to tell the player something waits here for a quiet moment: after the run, not
    /// over a page, not while a lesson goes on. What weighs most goes first, what has gone stale in the meantime is dropped,
    /// and the next push sweeps the card away: whoever pushes things is playing, not reading.
    /// </summary>
    public sealed partial class UIRoot
    {
        /// <summary>How much a card matters. The higher one goes first; anything up to <see cref="Small"/> is dropped when the player acts.</summary>
        static class Weight
        {
            public const int News = 1, Chain = 2, Small = 3, Goal = 4, Wish = 5, Bed = 5, Granted = 6, Town = 6, Codex = 7, Turn = 7, Paper = 8, Treat = 9, Rank = 10;
        }

        sealed class Moment { public string kind; public int weight; public float seconds, stale; public Func<VisualElement> show; }

        readonly List<Moment> _moments = new List<Moment>();
        Moment _moment;              // the one on the screen
        VisualElement _momentCard;
        float _momentFrom, _momentUntil, _momentNext;
        bool _armed;                 // a power is chosen, and waits for the finger

        /// <summary>
        /// Show a card at the next quiet moment. <paramref name="kind"/>: there is only one waiting of each kind, the newer one.
        /// <paramref name="seconds"/>: how long it stays. <paramref name="fresh"/>: how long it is worth waiting for.
        /// <paramref name="show"/> puts it on the screen and returns it, or null when there is no longer any point.
        /// </summary>
        void Soon(string kind, int weight, float seconds, float fresh, Func<VisualElement> show)
        {
            for (int i = _moments.Count - 1; i >= 0; i--)
                if (_moments[i].kind == kind) { if (_moments[i].weight > weight) return; _moments.RemoveAt(i); }
            _moments.Add(new Moment { kind = kind, weight = weight, seconds = seconds, stale = Time.unscaledTime + fresh, show = show });
            if (_moments.Count <= 5) return;
            int least = 0;
            for (int i = 1; i < _moments.Count; i++) if (_moments[i].weight < _moments[least].weight) least = i;
            _moments.RemoveAt(least);
        }

        float _handsAt = -9;   // when the player last had something in hand

        /// <summary>Nothing else has the player's attention.</summary>
        bool Calm => Playing && Time.unscaledTime > _handsAt + 1.4f && !Opened && !S.Busy && S.Score.Combo < 2 && _lesson == Lesson.None && _bars <= 0
                     && !S.SkippingNight && Time.unscaledTime > _runOverUntil;

        /// <summary>
        /// Something is open that lies where the cards come up: a page, the list of miracles, the web of history, and on a small screen what
        /// there is to know about somebody, or the drawer. It has that place to itself, for as long as it is open.
        /// </summary>
        bool Opened => _modal.childCount > 0 || _pick != null || _timelineOpen || Reading || _root.ClassListContains("compact") && !_hud.ClassListContains("drawer-closed");
        bool _opened;

        /// <summary>On a small screen the page about somebody needs the room of the cards.</summary>
        bool Reading => _root.ClassListContains("compact") && _inspector.style.display == DisplayStyle.Flex;

        /// <summary>
        /// So does the open drawer on a phone held sideways: the next press on the village closes it, and the cards are back.
        /// (Held upright, it only lies where the cards at the top come up, and leaves the bottom free.)
        /// </summary>
        bool DrawerOpen => _root.ClassListContains("compact") && !_root.ClassListContains("portrait") && !_hud.ClassListContains("drawer-closed");

        void TickMoments()
        {
            float now = Time.unscaledTime;
            // (something is held, or still rolls, or is about to be done: a card would lie right over it)
            bool armed = PC != null && PC.Active.HasValue;
            if (armed && !_armed) SweepCards();
            _armed = armed;
            if (armed || S.Hand != null && S.Hand.Busy || PC != null && PC.Captured) _handsAt = now;
            if (_moment != null && (_momentCard == null || _momentCard.parent == null || now > _momentUntil)) { _moment = null; _momentCard = null; _momentNext = now + 0.6f; }
            // the card at the top goes when something is opened under it (and comes again if nobody had the time to read it)
            bool opened = Opened;
            if (opened && !_opened && _momentCard?.parent == _bannerLayer) SweepCards();
            _opened = opened;
            // those at the bottom make room for the page about somebody, for the drawer and for the list of miracles, and none shows behind a dimmed page
            Show(_stack, _pick == null && !Reading && !DrawerOpen && !_timelineOpen && !armed && _modal.childCount == 0);
            for (int i = _moments.Count - 1; i >= 0; i--) if (now > _moments[i].stale) _moments.RemoveAt(i);
            if (_moment != null || _moments.Count == 0 || now < _momentNext || !Calm || HasCard(_stack)) return;
            Moment next = null;
            foreach (var m in _moments) if (next == null || m.weight > next.weight) next = m;
            _moments.Remove(next);
            var card = next.show();
            if (card == null) return;
            _moment = next; _momentCard = card; _momentFrom = now; _momentUntil = now + next.seconds + 1f;
        }

        /// <summary>The column at the bottom has a card in it that somebody opened by hand.</summary>
        bool HasCard(VisualElement column)
        {
            foreach (var ch in column.Children()) if (ch != _chainLayer) return true;
            return _chainLayer.childCount > 0;
        }

        /// <summary>Clears the column at the bottom, for something the player has asked for.</summary>
        void ClearCards()
        {
            for (int i = _stack.childCount - 1; i >= 0; i--) if (_stack[i] != _chainLayer) _stack.RemoveAt(i);
            _chainLayer.Clear();
        }

        /// <summary>The player has set something off: what was on the screen has been seen, and yesterday's news can go.</summary>
        void SweepCards()
        {
            if (_moment != null && _moment.kind != "paper" && _momentCard?.parent != null)
            {
                _momentCard.RemoveFromHierarchy();
                // what nobody has had the time to read comes again
                if (_moment.weight > Weight.Small && Time.unscaledTime - _momentFrom < 1.4f)
                {
                    if (_moment.kind == "rank") _rankShown = _rankBefore;
                    Soon(_moment.kind, _moment.weight, _moment.seconds, 60f, _moment.show);
                }
            }
            _chainLayer.Clear();
            _moments.RemoveAll(m => m.weight <= Weight.Small);
        }

        /// <summary>Another world, or none: nothing that was waiting belongs to it.</summary>
        void ForgetMoments()
        {
            _moments.Clear();
            _momentCard?.RemoveFromHierarchy();
            _moment = null; _momentCard = null;
            ClearCards();
            _bannerLayer.Q(className: "codex-reveal")?.RemoveFromHierarchy();
            _bannerEl?.RemoveFromHierarchy(); _bannerEl = null;
        }

        /// <summary>A slim card in the column at the bottom: a line above, what it is about, and something on the right.</summary>
        VisualElement SlimCard(string kicker, string title, string right, string look, float seconds)
        {
            var card = Div("news", look);
            var words = new VisualElement { pickingMode = PickingMode.Ignore }; words.style.flexShrink = 1; words.style.flexGrow = 1;
            words.Add(L(kicker, "news-kicker"));
            words.Add(L(title, "news-title"));
            foreach (var ch in words.Children()) ch.pickingMode = PickingMode.Ignore;
            card.Add(words);
            if (!string.IsNullOrEmpty(right)) card.Add(L(right, "wish-points", "news-right"));
            card.RegisterCallback<ClickEvent>(_ => card.RemoveFromHierarchy());
            _stack.Add(card);
            PopIn(card, 0.35f);
            FadeOutAndRemove(card, (long)(seconds * 1000), 400);
            return card;
        }

        // ------------------------------------------------------------------ news from the vale (things that happen on their own)

        float _newsNextAt;

        void QueueNews(SimEvent e)
        {
            if (!GameSettings.NewsPopups) return;
            bool town = e.type == SimEventType.TownEvent;
            if (!town && Time.unscaledTime < _newsNextAt) return;
            Soon("news", town ? Weight.Town : Weight.News, town ? 7f : 4.6f, 9f, () => NewsCard(e));
        }

        VisualElement NewsCard(SimEvent e)
        {
            _newsNextAt = Time.unscaledTime + 25f;   // the village has plenty to tell; the player has things to do
            bool town = e.type == SimEventType.TownEvent;
            var card = new VisualElement(); card.AddToClassList("news");
            if (town) card.AddToClassList("news-town");
            string kicker = e.type switch
            {
                SimEventType.TownEvent => "TOWN DAY", SimEventType.Arrival => "NEW IN THE VALE", SimEventType.Marriage => "A WEDDING",
                SimEventType.Birth => "A BIRTH", SimEventType.Death => "A DEATH", SimEventType.FireStarted => "FIRE!",
                SimEventType.Theft => "THIEF ABOUT", SimEventType.Sabotage => "MISCHIEF", SimEventType.Feud => "BAD BLOOD",
                SimEventType.Construction => "BUILDING", _ => "IN THE VALE",
            };
            var text = new VisualElement { pickingMode = PickingMode.Ignore }; text.style.flexShrink = 1; text.style.flexGrow = 1;
            text.Add(L(kicker, "news-kicker"));
            text.Add(L(e.title, "news-title"));
            foreach (var ch in text.Children()) ch.pickingMode = PickingMode.Ignore;
            card.Add(text);
            var pos = TerrainBuilder.Ground(e.pos);
            card.Add(Btn("Look", () => { Rig.Follow = null; Rig.FocusOn(pos, 34, GameSettings.ReduceMotion ? 0.01f : 1.2f); card.RemoveFromHierarchy(); }, "btn-ghost", "news-look"));
            card.Add(CloseX(card));
            _stack.Add(card);
            PopIn(card, 0.35f);
            if (town) Audio?.Ui("begin");
            FadeOutAndRemove(card, town ? 7000 : 4600, 500);
            return card;
        }
    }
}
