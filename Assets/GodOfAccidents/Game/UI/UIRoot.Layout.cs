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

        float _pageDpr; // device pixel ratio from the web page (Screen.dpi is unreliable in browsers)
        public void SetSafeInsets(Vector4 px, float dpr) { _pageInsets = px; if (dpr > 0) _pageDpr = dpr; _layoutW = -1; }

        void UpdateLayoutMode()
        {
            if (_root == null || (Screen.width == _layoutW && Screen.height == _layoutH && Screen.safeArea == _lastSafe)) return;
            _lastSafe = Screen.safeArea;
            _layoutW = Screen.width; _layoutH = Screen.height;
            bool portrait = Screen.height > Screen.width * 1.05f;
            // keep text a readable physical size: on phones (small screens in CSS pixels) design against a smaller canvas
            float dpr = _pageDpr > 0 ? _pageDpr : Screen.dpi > 0 ? Mathf.Max(1f, Screen.dpi / 96f) : 1f;
            float shortCss = Mathf.Min(Screen.width, Screen.height) / dpr;
            Vector2Int reference = portrait ? new Vector2Int(440, 820) : shortCss < 520 ? new Vector2Int(960, 540) : new Vector2Int(1280, 720);
            if (_doc != null && _doc.panelSettings != null)
            {
                _doc.panelSettings.referenceResolution = reference;
                _doc.panelSettings.match = 0.5f;
            }
            // width of the panel in UI units
            float scale = Mathf.Sqrt((Screen.width / (float)reference.x) * (Screen.height / (float)reference.y));
            float uiWidth = Screen.width / Mathf.Max(0.01f, scale);
            bool phone = shortCss < 520; // a phone in any orientation gets the compact layout
            bool compact = portrait || phone || uiWidth < 1100;
            _root.EnableInClassList("portrait", portrait);
            _root.EnableInClassList("compact", compact);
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
            var sa = Screen.safeArea;
            float l = Mathf.Max(_pageInsets.x, sa.xMin), r = Mathf.Max(_pageInsets.z, Screen.width - sa.xMax);
            float t = Mathf.Max(_pageInsets.y, Screen.height - sa.yMax), b = Mathf.Max(_pageInsets.w, sa.yMin);
            float k = 1f / Mathf.Max(0.01f, scale);
            foreach (var layer in _root.Children())
            {
                if (!layer.ClassListContains("layer")) continue;
                layer.style.left = l * k; layer.style.right = r * k; layer.style.top = t * k; layer.style.bottom = b * k;
                // toasts sit under the top bar (two rows in portrait)
                if (layer == _toasts)
                {
                    // landscape: under the top bar; portrait: just above the energy bar, clear of the two-row top and the drawer
                    if (_root.ClassListContains("portrait")) { layer.style.top = StyleKeyword.Auto; layer.style.bottom = b * k + 150; }
                    else layer.style.top = t * k + 70;
                }
            }
        }

        // ------------------------------------------------------------------ "folding time" veil for long jobs

        VisualElement _veil, _veilProgress, _veilFill;
        Label _veilWhen;
        Button _veilStop;
        IEnumerator<Progress> _veilSteps;
        int _veilFrames;
        float _veilSince;

        /// <summary>
        /// Run a job that lives history again (load, branch, replay, glimpse) a slice per frame. The village keeps
        /// drawing, the bar keeps moving and says which year it has reached, and the player can change their mind:
        /// however long it takes, it never looks stuck.
        /// </summary>
        public void Veil(string message, IEnumerable<Progress> steps, bool canStop = true)
        {
            if (_veilSteps != null) return; // one at a time: a second tap on the same button
            _veil = new VisualElement { pickingMode = PickingMode.Position };
            _veil.AddToClassList("screen"); _veil.AddToClassList("veil");
            _veil.Add(L(message, "veil-text"));
            _veilProgress = new VisualElement(); _veilProgress.AddToClassList("veil-progress");
            var track = new VisualElement(); track.AddToClassList("veil-track");
            _veilFill = new VisualElement(); _veilFill.AddToClassList("veil-fill");
            track.Add(_veilFill);
            _veilProgress.Add(track);
            _veilWhen = L("", "veil-when");
            _veilProgress.Add(_veilWhen);
            _veilStop = canStop ? Btn("Stop", EndVeil, "btn-ghost", "veil-stop") : null;
            if (canStop) { _veilProgress.Add(_veilStop); _veilStop.style.visibility = Visibility.Hidden; }
            _veilProgress.style.visibility = Visibility.Hidden; // a quick job never flashes a bar
            _veil.Add(_veilProgress);
            _adLayer.Add(_veil);
            _veilSteps = steps.GetEnumerator();
            _veilFrames = 2; // let the veil appear before the work begins
            _veilSince = Time.realtimeSinceStartup;
            S.Busy = true;
        }

        void TickVeil()
        {
            if (_veilSteps == null || --_veilFrames > 0) return;
            float until = Time.realtimeSinceStartup + 0.03f;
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
            _veilProgress.style.visibility = Visibility.Visible;
            _veilFill.style.width = new Length(Mathf.Clamp01(p.part) * 100, LengthUnit.Percent);
            _veilWhen.text = $"{Mathf.FloorToInt(Mathf.Clamp01(p.part) * 100)}%  ·  Year {SimTime.Year1(p.time)}, {SimTime.SeasonOf(p.time)}";
            if (_veilStop != null && waited > 2f) _veilStop.style.visibility = Visibility.Visible;
        }

        void EndVeil()
        {
            var steps = _veilSteps;
            _veilSteps = null;
            S.Busy = false;
            steps?.Dispose();
            _veil?.RemoveFromHierarchy();
            _veil = null;
        }

        // ------------------------------------------------------------------ snapped-target label

        Label _snapLabel;

        /// <summary>Names the villager or spot a tap would hit before the player confirms it.</summary>
        void TickSnapLabel()
        {
            if (_snapLabel == null)
            {
                _snapLabel = L("", "snap-label");
                _snapLabel.pickingMode = PickingMode.Ignore;
                _bannerLayer.Add(_snapLabel);
            }
            bool show = PC != null && PC.HasSnap && S.Mode == SessionMode.Playing && Rig != null && Rig.Cam != null;
            Show(_snapLabel, show);
            if (!show) return;
            var sp = Rig.Cam.WorldToScreenPoint(PC.SnapWorld + Vector3.up * 3.2f);
            if (sp.z < 0) { Show(_snapLabel, false); return; }
            var p = RuntimePanelUtils.ScreenToPanel(_root.panel, new Vector2(sp.x, Screen.height - sp.y));
            _snapLabel.text = PC.SnapLabel;
            _snapLabel.style.left = p.x - 110;
            _snapLabel.style.top = p.y - 28;
        }

        void RestoreHud() => Show(_hud, S != null && S.Mode != SessionMode.Menu && !_timelineOpen && _modal.childCount == 0);

        // ------------------------------------------------------------------ small-screen drawer for the side panels

        Button _tabGoals, _tabChron;

        /// <summary>On compact screens Goals and Chronicle share one drawer with tabs; tapping the open tab tucks it away.</summary>
        VisualElement BuildDrawerTabs()
        {
            var tabs = new VisualElement();
            tabs.AddToClassList("drawer-tabs");
            _tabGoals = Btn("Goals", () => SetDrawer("drawer-goals"), "drawer-tab");
            _tabChron = Btn("Chronicle", () => SetDrawer("drawer-chron"), "drawer-tab");
            tabs.Add(_tabGoals); tabs.Add(_tabChron);
            SetDrawer("drawer-goals");
            return tabs;
        }

        void SetDrawer(string mode)
        {
            bool closing = _hud.ClassListContains(mode);
            _hud.RemoveFromClassList("drawer-goals"); _hud.RemoveFromClassList("drawer-chron"); _hud.RemoveFromClassList("drawer-closed");
            _hud.AddToClassList(closing ? "drawer-closed" : mode);
            _tabGoals?.EnableInClassList("btn-on", !closing && mode == "drawer-goals");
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

        void AdEnergy()
        {
            var w = S.World;
            if (w != null && w.Energy >= w.Scenario.maxEnergy - 0.05f) { Toast("Your divine energy is already full."); return; }
            Rewarded(GOA.Services.Placements.ExtraEnergy, () => S.GrantEnergy(3));
        }

        void AdGlimpse() => Rewarded(GOA.Services.Placements.GlimpseOfFuture, () => { S.GlimpseArmed = true; Toast("Your next intervention will be foreseen before it happens."); });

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
            var p = RuntimePanelUtils.ScreenToPanel(_root.panel, new Vector2(sp.x, Screen.height - sp.y));
            _guideLabel.text = "NOW!  Distract " + c.Name;
            _guideLabel.style.left = p.x - 150;
            _guideLabel.style.top = p.y - 40;
            float pulse = 1f + Mathf.Sin(Time.unscaledTime * 6f) * 0.06f;
            _guideLabel.style.scale = new Scale(new Vector3(pulse, pulse, 1));
        }

        // ------------------------------------------------------------------ news from the vale (things that happen on their own)

        SimEvent _newsPending;
        float _newsNextAt;
        VisualElement _newsEl;

        void QueueNews(SimEvent e)
        {
            // town days always win the slot; otherwise the latest piece of news
            if (_newsPending == null || e.type == SimEventType.TownEvent || _newsPending.type != SimEventType.TownEvent) _newsPending = e;
        }

        void TickNews()
        {
            if (_newsPending == null || Time.unscaledTime < _newsNextAt || _modal.childCount > 0 || _timelineOpen) return;
            if (!GameSettings.NewsPopups) { _newsPending = null; return; }
            var e = _newsPending; _newsPending = null;
            _newsNextAt = Time.unscaledTime + 6f;
            _newsEl?.RemoveFromHierarchy();
            var card = new VisualElement(); card.AddToClassList("news");
            if (e.type == SimEventType.TownEvent) card.AddToClassList("news-town");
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
            card.Add(Btn("Look", () => { Rig.Follow = null; Rig.FocusOn(pos, 40, GameSettings.ReduceMotion ? 0.01f : 1.2f); card.RemoveFromHierarchy(); }, "btn-ghost", "news-look"));
            card.Add(CloseX(card));
            _bannerLayer.Add(card);
            _newsEl = card;
            PopIn(card, 0.35f);
            if (e.type == SimEventType.TownEvent) Audio?.Ui("begin");
            FadeOutAndRemove(card, e.type == SimEventType.TownEvent ? 7000 : 4600, 500);
        }
    }
}
