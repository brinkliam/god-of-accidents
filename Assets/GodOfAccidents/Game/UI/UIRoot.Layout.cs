using System;
using System.Collections.Generic;
using GOA.Sim;
using UnityEngine;
using UnityEngine.UIElements;

namespace GOA.Game
{
    /// <summary>Adapts the interface to the window: compact on narrow screens, regrouped in portrait.</summary>
    public sealed partial class UIRoot
    {
        int _layoutW = -1, _layoutH = -1;
        Vector4 _pageInsets;   // from the web page (left, top, right, bottom) in screen pixels
        Rect _lastSafe;
        float _safeBottom;

        float _pageDpr; // device pixel ratio from the web page (Screen.dpi is unreliable in browsers)
        public void SetSafeInsets(Vector4 px, float dpr) { _pageInsets = px; if (dpr > 0) _pageDpr = dpr; _layoutW = -1; }

        bool _fingers;   // a phone or a tablet: no mouse, no keys

        void UpdateLayoutMode()
        {
            if (_root == null || (Frame.Width == _layoutW && Frame.Height == _layoutH && Frame.SafeArea == _lastSafe)) return;
            _lastSafe = Frame.SafeArea;
            _layoutW = Frame.Width; _layoutH = Frame.Height;
            bool portrait = Frame.Height > Frame.Width * 1.05f;
            // keep text a readable physical size: on phones (small screens in CSS pixels) design against a smaller canvas
            float dpr = _pageDpr > 0 ? _pageDpr : Screen.dpi > 0 ? Mathf.Max(1f, Screen.dpi / 96f) : 1f;
            float shortCss = Mathf.Min(Frame.Width, Frame.Height) / dpr;
            // held upright, the five powers need every one of those 440 units: a taller phone gives more height, never less width
            Vector2Int reference = portrait ? new Vector2Int(440, 780) : shortCss < 520 ? new Vector2Int(960, 540) : new Vector2Int(1280, 720);
            if (_doc != null && _doc.panelSettings != null)
            {
                _doc.panelSettings.referenceResolution = reference;
                _doc.panelSettings.screenMatchMode = portrait ? PanelScreenMatchMode.Expand : PanelScreenMatchMode.MatchWidthOrHeight;
                _doc.panelSettings.match = 0.5f;
            }
            // width of the panel in UI units
            float kx = Frame.Width / (float)reference.x, ky = Frame.Height / (float)reference.y;
            float scale = portrait ? Mathf.Min(kx, ky) : Mathf.Sqrt(kx * ky);
            float uiWidth = Frame.Width / Mathf.Max(0.01f, scale);
            bool phone = shortCss < 520; // a phone in any orientation gets the compact layout
            bool compact = portrait || phone || uiWidth < 1100;
            _fingers = phone || Application.isMobilePlatform;
            _root.EnableInClassList("portrait", portrait);
            _root.EnableInClassList("compact", compact);
            _root.EnableInClassList("snug", !compact && uiWidth < 1290);   // room for everything but the last few words
            if (!compact) _hud?.RemoveFromClassList("chips-open");
            ApplySafeArea(scale);
            RefreshHudNow();
        }

        /// <summary>
        /// Keep every layer clear of notches and rounded corners: the larger of the page's env(safe-area-inset-*) and
        /// Unity's Screen.safeArea (native builds), converted to UI units.
        /// </summary>
        void ApplySafeArea(float scale)
        {
            var sa = Frame.SafeArea;
            float l = Mathf.Max(_pageInsets.x, sa.xMin), r = Mathf.Max(_pageInsets.z, Frame.Width - sa.xMax);
            float t = Mathf.Max(_pageInsets.y, Frame.Height - sa.yMax), b = Mathf.Max(_pageInsets.w, sa.yMin);
            float k = 1f / Mathf.Max(0.01f, scale);
            _safeBottom = b * k;
            foreach (var layer in _root.Children())
            {
                if (!layer.ClassListContains("layer")) continue;
                layer.style.left = l * k; layer.style.right = r * k; layer.style.top = t * k; layer.style.bottom = b * k;
                if (layer == _toasts) layer.style.top = StyleKeyword.Auto;   // on top of the pop-ups at the bottom (see TickPlay)
            }
        }

        // ------------------------------------------------------------------ "folding time" veil for long jobs

        VisualElement _veil, _veilProgress, _veilFill;
        Label _veilWhen;
        Button _veilStop;
        IEnumerator<Progress> _veilSteps;
        int _veilFrames, _veilLeaving;
        float _veilSince, _veilFunAt;
        bool _veilShown;
        Label _veilFun;
        VisualElement _veilFrog;

        static readonly string[] Errands =
        {
            "Catching the goats", "Rolling the barrels back up", "Drying the washing", "Counting the frogs", "Waking the baker", "Picking melons out of the well",
            "Apologising to the bees", "Straightening the shop sign", "Sweeping up the confetti", "Finding everybody's hat", "Hiding the evidence", "Blaming the wind",
        };
        int _errand = -1;

        /// <summary>
        /// Run a job that lives history again (load, branch, replay, glimpse) a slice per frame. The bar keeps moving and says
        /// which year it has reached, and the player can change their mind: however long it takes, it never looks stuck. A job
        /// that takes longer gets a page of its own. Nothing is drawn behind that page, so the computer can get on with it.
        /// </summary>
        public void Veil(string message, IEnumerable<Progress> steps, bool canStop = true)
        {
            if (_veilSteps != null) return; // one at a time: a second tap on the same button
            _veil?.RemoveFromHierarchy(); _veilLeaving = 0; _veilShown = false;
            _veil = new VisualElement { pickingMode = PickingMode.Position };
            _veil.AddToClassList("screen"); _veil.AddToClassList("veil");
            _veil.Add(L(message, "veil-text"));
            _veilProgress = new VisualElement(); _veilProgress.AddToClassList("veil-progress");
            var track = new VisualElement(); track.AddToClassList("veil-track");
            _veilFill = new VisualElement(); _veilFill.AddToClassList("veil-fill");
            track.Add(_veilFill);
            _veilFrog = new UIIcon("frog", 40) { Tint = new Color(0.55f, 0.85f, 0.35f) }; _veilFrog.AddToClassList("veil-frog");
            var lane = new VisualElement(); lane.AddToClassList("veil-lane");
            lane.Add(track); lane.Add(_veilFrog);
            _veilProgress.Add(lane);
            _veilWhen = L("", "veil-when");
            _veilProgress.Add(_veilWhen);
            _veilFun = L("", "veil-fun"); _veilFunAt = 0;
            _veilProgress.Add(_veilFun);
            _veilStop = canStop ? Btn("Stop", EndVeil, "btn-ghost", "veil-stop") : null;
            if (canStop) { _veilProgress.Add(_veilStop); _veilStop.style.visibility = Visibility.Hidden; }
            _veilProgress.style.visibility = Visibility.Hidden; // a quick job never flashes a bar
            _veil.Add(_veilProgress);
            _adLayer.Add(_veil);
            UnderVeil(0);
            _veilSteps = steps.GetEnumerator();
            _veilFrames = 2; // let the veil appear before the work begins
            _veilSince = Time.realtimeSinceStartup;
            S.Busy = true;
        }

        /// <summary>The words of whatever lies under the page would shine through its own while it comes and goes.</summary>
        void UnderVeil(float seen)
        {
            foreach (var layer in new[] { _menu, _hud, _floating, _overlay, _bannerLayer, _toasts }) layer.style.opacity = seen;
        }

        void TickVeil()
        {
            if (_veilLeaving > 0)
            {
                // the world is drawn for the first time behind the page, where nobody sees it stutter; then the page fades
                if (--_veilLeaving == 0) { _veil.pickingMode = PickingMode.Ignore; _veil.Clear(); FadeOutAndRemove(_veil, 0, 350); _veil = null; UnderVeil(1); }
                return;
            }
            if (_veilSteps == null || --_veilFrames > 0) return;
            float until = Time.realtimeSinceStartup + (Rig.Blind ? 0.09f : 0.03f);
            bool more = true;
            try { while (more && Time.realtimeSinceStartup < until) more = _veilSteps.MoveNext(); }
            catch (Exception ex)
            {
                Debug.LogWarning("[GOA] a long job failed: " + ex);
                EndVeil();
                Toast("That could not be finished. Nothing was changed.");
                return;
            }
            if (!more) { EndVeil(); return; }
            float waited = Time.realtimeSinceStartup - _veilSince;
            if (waited < 0.35f) return;
            var p = _veilSteps.Current;
            if (!_veilShown) { _veilShown = true; _veil.AddToClassList("veil-full"); _veilProgress.style.visibility = Visibility.Visible; }
            if (waited > 0.8f) Rig.Blind = true;   // the page has faded in by now
            var part = new Length(Mathf.Clamp01(p.part) * 100, LengthUnit.Percent);
            _veilFill.style.width = part;
            _veilFrog.style.left = part;
            if (!GameSettings.ReduceMotion) _veilFrog.style.translate = new Translate(0, -13 * Mathf.Abs(Mathf.Sin(Time.realtimeSinceStartup * 5.5f)));
            if (Time.realtimeSinceStartup > _veilFunAt)
            {
                _veilFunAt = Time.realtimeSinceStartup + 2.6f;
                _errand = _errand < 0 ? UnityEngine.Random.Range(0, Errands.Length) : (_errand + 1) % Errands.Length;
                _veilFun.text = Errands[_errand] + "...";
            }
            _veilWhen.text = $"{Mathf.FloorToInt(Mathf.Clamp01(p.part) * 100)}%  ·  Year {SimTime.Year1(p.time)}, {SimTime.SeasonOf(p.time)}";
            if (_veilStop != null && waited > 2f) _veilStop.style.visibility = Visibility.Visible;
        }

        void EndVeil()
        {
            var steps = _veilSteps;
            _veilSteps = null;
            S.Busy = false;
            steps?.Dispose();
            if (Rig.Blind) { Rig.Blind = false; _veilLeaving = 4; return; }
            _veil?.RemoveFromHierarchy();
            _veil = null;
            UnderVeil(1);
        }

        // ------------------------------------------------------------------ snapped-target label

        Label _snapLabel;

        Label _reachLabel; string _farWas = ""; float _farBump;
        Rect _captionPlace;     // the comic words keep out of it
        bool _captionBeside;

        /// <summary>How far the pebble has rolled, beside the pebble; whom somebody is being led to, beside the light.</summary>
        void TickHandLabel()
        {
            if (_reachLabel == null)
            {
                _reachLabel = new Label { pickingMode = PickingMode.Ignore, usageHints = UsageHints.DynamicTransform };
                _reachLabel.AddToClassList("word"); _reachLabel.AddToClassList("far");
                _floating.Add(_reachLabel);
            }
            var h = S.Hand;
            var p = h != null && h.Caption.Length > 0 && S.Mode == SessionMode.Playing && _modal.childCount == 0 && !_timelineOpen ? OnLayer(_floating, h.CaptionAt) : null;
            Show(_reachLabel, p.HasValue);
            _captionPlace = default;
            if (!p.HasValue) { _farWas = ""; return; }
            if (h.CaptionBest && !_farWas.EndsWith("!")) _farBump = 0;
            _farBump += Time.unscaledDeltaTime;
            if (_farWas != h.Caption) _reachLabel.text = _farWas = h.Caption;
            _reachLabel.EnableInClassList("far-best", h.CaptionBest); _reachLabel.EnableInClassList("far-small", h.CaptionSmall);
            var size = _reachLabel.layout.size; var area = _floating.layout;
            if (float.IsNaN(size.x)) return;
            float s = h.CaptionBest && !GameSettings.ReduceMotion ? 1 + 0.35f * Mathf.Exp(-_farBump * 5f) : 1;
            float x = p.Value.x - size.x / 2, y = p.Value.y - size.y;
            _captionBeside = y < (_captionBeside ? 184 : 162);
            if (_captionBeside)     // the goal and the run of luck lie up there, and the finger is below: beside it, then
            {
                var thing = OnLayer(_floating, h.CaptionAt - Vector3.up * (h.CaptionSmall ? 3.4f : 1.6f)) ?? p.Value;
                x = thing.x < area.width / 2 ? thing.x + 26 : thing.x - 26 - size.x;
                y = Mathf.Max(162, thing.y - size.y / 2);
            }
            _captionPlace = new Rect(Mathf.Clamp(x, 6, Mathf.Max(6, area.width - size.x - 6)), Mathf.Clamp(y, 104, Mathf.Max(104, area.height - 150)), size.x, size.y);
            _reachLabel.style.translate = new Translate(_captionPlace.x, _captionPlace.y);
            _reachLabel.style.scale = new Scale(new Vector3(s, s, 1));
        }

        /// <summary>Names the villager or spot a tap would hit before the player confirms it.</summary>
        void TickSnapLabel()
        {
            TickHandLabel();
            if (_snapLabel == null)
            {
                _snapLabel = L("", "snap-label");
                _snapLabel.pickingMode = PickingMode.Ignore;
                _bannerLayer.Add(_snapLabel);
            }
            bool show = PC != null && PC.HasSnap && PC.SnapLabel.Length > 0 && S.Mode == SessionMode.Playing && Rig != null && Rig.Cam != null;
            Show(_snapLabel, show);
            if (!show) return;
            var sp = Rig.Cam.WorldToScreenPoint(PC.SnapWorld + Vector3.up * 3.2f);
            if (sp.z < 0) { Show(_snapLabel, false); return; }
            var p = RuntimePanelUtils.ScreenToPanel(_root.panel, new Vector2(sp.x, Frame.Height - sp.y));
            _snapLabel.text = PC.SnapLabel;
            _snapLabel.style.left = p.x - 110;
            _snapLabel.style.top = p.y - 28;
        }

        void RestoreHud() => Show(_hud, S != null && S.Mode != SessionMode.Menu && !_timelineOpen && _modal.childCount == 0);

        // ------------------------------------------------------------------ small-screen drawer for the side panels

        Button _tabGoals, _tabToday, _tabChron;

        VisualElement _ticket;
        UIIcon _ticketIcon;
        Label _ticketText, _ticketCount;
        bool _ticketToday;
        string _ticketShown = "";
        int _ticketTask = -1;
        float _ticketUntil, _ticketTurn;
        readonly int[] _ticketSeen = new int[3];

        /// <summary>
        /// On small screens the next goal and today's tasks are one line that takes turns; the full lists wait behind a tap.
        /// The village is what there is to look at.
        /// </summary>
        VisualElement BuildTicket()
        {
            _ticket = Div("ticket");
            _ticketIcon = new UIIcon("star", 17) { Tint = new Color(1f, 0.82f, 0.4f) };
            _ticketText = L("", "ticket-text"); _ticketCount = L("", "ticket-count");
            _ticket.Add(_ticketIcon); _ticket.Add(_ticketText); _ticket.Add(_ticketCount);
            _ticket.Query<VisualElement>().ForEach(v => { if (v != _ticket) v.pickingMode = PickingMode.Ignore; });
            _ticket.RegisterCallback<ClickEvent>(_ => { Audio?.Ui("select"); SetDrawer(_ticketToday ? "drawer-today" : "drawer-goals"); });
            return _ticket;
        }

        void RefreshTicket()
        {
            float now = Time.unscaledTime;
            var c = S.Challenge;
            var p = Profile.Data.progress;
            bool tasks = S.World.Mischief && Profile.Data.guided && !Today.AllDone;
            var all = Today.Tasks;
            // a task that has just moved on is worth a look
            for (int i = 0; i < 3; i++)
            {
                if (tasks && p[i] > _ticketSeen[i]) { _ticketTask = i; _ticketUntil = now + 3.5f; }
                _ticketSeen[i] = p[i];
            }
            int goal = -1, done = 0, open = -1;
            for (int i = 0; i < c.steps.Count; i++) if (c.steps[i].done) done++; else if (goal < 0) goal = i;
            for (int i = 0; i < 3 && tasks; i++) if (p[i] < all[i].need) { open = i; break; }
            if (now > _ticketTurn) { _ticketTurn = now + 8f; _ticketToday = !_ticketToday; }
            bool hot = now < _ticketUntil && _ticketTask >= 0;
            if (hot) _ticketToday = true;
            if (open < 0 && !hot) _ticketToday = false;
            if (goal < 0 && open >= 0) _ticketToday = true;
            string text, count;
            if (_ticketToday) { int i = hot ? _ticketTask : open; text = all[i].text; count = $"{N(p[i])}/{N(all[i].need)}"; }
            else if (goal >= 0) { text = c.steps[goal].text; count = $"{done}/{c.steps.Count}"; }
            else { text = "Everything is done. For now."; count = ""; }
            _ticket.EnableInClassList("ticket-none", _lesson != Lesson.None || c.steps.Count == 0 && !tasks);   // (where it is shown at all is up to the style sheet)
            string sig = text + count;
            if (sig == _ticketShown) return;
            bool moved = _ticketShown.StartsWith(text);
            _ticketShown = sig;
            _ticketText.text = text; _ticketCount.text = count;
            _ticketIcon.Set(_ticketToday ? "gift" : "star");
            if (moved || hot) PopIn(_ticket, 0.35f);
        }

        /// <summary>On compact screens Goals, Today and Chronicle share one drawer with tabs; tapping the open tab tucks it away.</summary>
        VisualElement BuildDrawerTabs()
        {
            var tabs = new VisualElement();
            tabs.AddToClassList("drawer-tabs");
            _tabGoals = Btn("Goals", () => SetDrawer("drawer-goals"), "drawer-tab");
            _tabToday = Btn("Today", () => SetDrawer("drawer-today"), "drawer-tab", "tab-today");
            _tabChron = Btn("Chronicle", () => SetDrawer("drawer-chron"), "drawer-tab");
            tabs.Add(_tabGoals); tabs.Add(_tabToday); tabs.Add(_tabChron);
            tabs.Add(IconBtn("close", () => SetDrawer("drawer-closed"), "Close", 12, "drawer-tab", "drawer-x"));
            SetDrawer("drawer-closed");
            return tabs;
        }

        void SetDrawer(string mode)
        {
            bool closing = mode == "drawer-closed" || _hud.ClassListContains(mode);
            foreach (var m in new[] { "drawer-goals", "drawer-today", "drawer-chron", "drawer-closed" }) _hud.RemoveFromClassList(m);
            _hud.AddToClassList(closing ? "drawer-closed" : mode);
            _root.EnableInClassList("drawer-open", !closing);
            if (!closing) ClosePick();      // (the list of miracles needs the same room)
            _tabGoals?.EnableInClassList("btn-on", !closing && mode == "drawer-goals");
            _tabToday?.EnableInClassList("btn-on", !closing && mode == "drawer-today");
            _tabChron?.EnableInClassList("btn-on", !closing && mode == "drawer-chron");
        }

        /// <summary>Forgotten Genius opening: fly to Wren, open her card, and say what to watch for.</summary>
        void GuideToWren()
        {
            var w = S.World;
            var wren = w?.FindCitizen("Wren Ashdown");
            if (wren == null) return;
            var at = S.View.PositionOf(PickKind.Citizen, wren.id, S.DisplayTime);
            // a wider, higher shot so roofs never hide her (she may still be indoors at dawn)
            Rig.FocusOn(at, 58, GameSettings.ReduceMotion ? 0.01f : 1.8f, null, 54f);
            Rig.Follow = () => S.View.PositionOf(PickKind.Citizen, wren.id, S.DisplayTime);
            Inspect(new PickResult { kind = PickKind.Citizen, id = wren.id, point = at });
            Toast("This is Wren. Watch her day - when old Ambrose walks by in the afternoon, a violet marker will show you the moment.");
        }

        void RefreshHudNow() => _hudTick = 0;

        // An ad is only offered when there is one and when what it gives would be of use: nobody watches one for nothing.
        // (In a challenge the acts are counted, so that more energy buys nothing there.)
        // (Nor in a round against the clock: it has an offer of its own at the end.)
        bool EnergyAd => Playing && S.Round == null && S.World.Scenario.maxInterventions == 0 && S.World.Energy < S.World.Scenario.maxEnergy - 0.5f
                         && CanOffer(GOA.Services.Placements.ExtraEnergy);
        bool GlimpseAd => Playing && S.Round == null && !S.GlimpseArmed && (S.World.Scenario.maxInterventions == 0 || S.World.InterventionCount < S.World.Scenario.maxInterventions)
                          && CanOffer(GOA.Services.Placements.GlimpseOfFuture);

        void AdEnergy()
        {
            var w = S.World;
            if (w != null && w.Energy >= w.Scenario.maxEnergy - 0.05f) { Toast("Your divine energy is already full."); return; }
            Rewarded(GOA.Services.Placements.ExtraEnergy, () => S.GrantEnergy(3));
        }

        void AdGlimpse() => Rewarded(GOA.Services.Placements.GlimpseOfFuture, () => { S.EarnGlimpse(); Toast("Now choose a power: you will see what comes of it before it happens."); });

        // ------------------------------------------------------------------ the guided moment's "NOW!" cue

        int _guideId = -1;
        float _guideUntil;
        Label _guideLabel;

        void TickGuideLabel()
        {
            if (_guideLabel == null)
            {
                _guideLabel = L("", "guide-label");
                _guideLabel.pickingMode = PickingMode.Ignore;
                _bannerLayer.Add(_guideLabel); // above the HUD panels
            }
            bool show = _guideId >= 0 && Time.unscaledTime < _guideUntil && S.Mode == SessionMode.Playing && S.World != null
                        && S.View.CitizenVisible(_guideId) && Rig?.Cam != null;
            Show(_guideLabel, show);
            if (!show) return;
            var c = S.World.GetCitizen(_guideId);
            var at = S.View.PositionOf(PickKind.Citizen, _guideId, S.DisplayTime) + Vector3.up * 4.2f;
            var sp = Rig.Cam.WorldToScreenPoint(at);
            if (sp.z < 0) { Show(_guideLabel, false); return; }
            var p = RuntimePanelUtils.ScreenToPanel(_root.panel, new Vector2(sp.x, Frame.Height - sp.y));
            _guideLabel.text = "NOW!  Distract " + c.Name;
            _guideLabel.style.left = p.x - 150;
            _guideLabel.style.top = p.y - 40;
            float pulse = 1f + Mathf.Sin(Time.unscaledTime * 6f) * 0.06f;
            _guideLabel.style.scale = new Scale(new Vector3(pulse, pulse, 1));
        }
    }
}
