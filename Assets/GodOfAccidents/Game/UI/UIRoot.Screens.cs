using System;
using System.Collections.Generic;
using System.Linq;
using GOA.Services;
using GOA.Sim;
using UnityEngine;
using UnityEngine.UIElements;

namespace GOA.Game
{
    public sealed partial class UIRoot
    {
        // ------------------------------------------------------------------ main menu

        void BuildMenu()
        {
            var screen = new VisualElement(); screen.AddToClassList("screen"); screen.AddToClassList("vignette");
            screen.Add(BuildTitle());
            screen.Add(L("One little push. A whole village in trouble.", "title-sub"));
            _menuRank = L("", "menu-rank");
            screen.Add(_menuRank);
            var col = new VisualElement(); col.AddToClassList("menu-col");
            var cont = Btn("CONTINUE", () => { Audio?.Ui("begin"); Veil("Remembering your world", S.LoadSteps()); }, "btn-menu", "btn-primary");
            cont.name = "continue";
            col.Add(cont);
            // somebody's first game is one tap away: no seeds, no settings
            var play = Btn("PLAY", PlayAny, "btn-menu", "btn-primary");
            play.name = "play";
            col.Add(play);
            // one tap away, too: the round of the day, once they know what a prank is
            var rush = Btn("TODAY'S RUSH", ToRush, "btn-menu");
            rush.name = "rush";
            _menuRush = Div("menu-rush"); _menuRush.pickingMode = PickingMode.Ignore;
            rush.Add(_menuRush);
            col.Add(rush);
            var more = Div("menu-more");    // in pairs where a screen is wider than high: it has no room for six in a column
            var worlds = Btn("NEW WORLD", ShowNewWorld, "btn-menu");
            worlds.name = "worlds";
            more.Add(worlds);
            more.Add(Btn("CHALLENGES", ShowChallenges, "btn-menu"));
            more.Add(Btn("CODEX", ShowCodex, "btn-menu"));
            more.Add(Btn("SETTINGS", ShowSettings, "btn-menu"));
            col.Add(more);
            screen.Add(col);
            screen.Add(L($"v{Application.version} · Thistlewick Vale", "footer"));
            _menu.Add(screen);
            _menu.RegisterCallback<GeometryChangedEvent>(_ => RefreshMenu());
        }

        readonly List<Label> _letters = new List<Label>();
        int _loose = 4;
        float _looseAt = -100;

        /// <summary>The name of the game, letter by letter, so that one of them can always be in trouble.</summary>
        VisualElement BuildTitle()
        {
            var title = Div("title");
            foreach (var line in new[] { "GOD OF", "ACCIDENTS" })
            {
                bool big = line == "ACCIDENTS";
                var row = Div("title-row"); if (!big) row.AddToClassList("title-small");
                foreach (char c in line)
                {
                    if (c == ' ') { row.Add(Div("title-gap")); continue; }
                    var l = L(c.ToString(), "title-l");
                    l.pickingMode = PickingMode.Ignore;
                    row.Add(l);
                    if (!big) continue;
                    l.usageHints = UsageHints.DynamicTransform;
                    l.style.transformOrigin = new TransformOrigin(Length.Percent(18), Length.Percent(20));   // they hang by a corner
                    _letters.Add(l);
                }
                title.Add(row);
            }
            return title;
        }

        /// <summary>One letter after another loses its footing, swings by a corner for a while, and is put back.</summary>
        void TickTitle()
        {
            if (S.Mode != SessionMode.Menu || _letters.Count == 0) return;
            float now = Time.unscaledTime, t = now - _looseAt;
            if (GameSettings.ReduceMotion) { _letters[4].style.rotate = new Rotate(new Angle(16, AngleUnit.Degree)); return; }
            if (t > 4.6f)
            {
                _letters[_loose].style.rotate = StyleKeyword.Null; _letters[_loose].style.translate = StyleKeyword.Null;
                _loose = (_loose + UnityEngine.Random.Range(1, _letters.Count)) % _letters.Count;
                _looseAt = now; t = 0;
            }
            float angle = 0, up = 0;
            if (t < 3.1f) angle = 27f * (1 - Mathf.Exp(-t * 1.5f) * Mathf.Cos(t * 7.5f));
            else if (t < 3.7f) { float u = (t - 3.1f) / 0.6f; angle = 27f * (1 - Mathf.SmoothStep(0, 1, Mathf.Min(1, u * 1.6f))); up = Mathf.Sin(u * Mathf.PI) * 16f; }
            _letters[_loose].style.rotate = new Rotate(new Angle(angle, AngleUnit.Degree));
            _letters[_loose].style.translate = new Translate(0, -up);
        }

        void RefreshMenu()
        {
            Show(_menu.Q("continue"), S.HasSave);
            Show(_menu.Q("play"), !S.HasSave);
            _menu.Q<Button>("worlds").text = S.Shelf.All.Count > 0 ? "YOUR WORLDS" : "NEW WORLD";
            _menuRank.text = Profile.Data.points > 0 ? $"{Profile.Title(Profile.Rank)}  ·  {N(Profile.Data.points)} mischief" : "";
            Show(_menu.Q("rush"), Rush.Open && Profile.Data.guided);
            // the stars of today's best round, or a word that there is a village nobody here has seen yet
            int best = Rush.BestOf(Profile.Data, Rush.Name(DateTime.Now)), stars = Rush.Stars(best, Rush.Of(DateTime.Now).par);
            if (best == _menuRushShown) return;
            _menuRushShown = best;
            _menuRush.Clear();
            if (best == 0) _menuRush.Add(L("NEW", "menu-new"));
            else for (int i = 0; i < 3; i++) _menuRush.Add(new UIIcon(i < stars ? "star" : "starEmpty", 17) { Tint = Gold });
            foreach (var ch in _menuRush.Children()) ch.pickingMode = PickingMode.Ignore;
        }

        VisualElement _menuRush;
        int _menuRushShown = -1;

        void PlayAny()
        {
            Audio?.Ui("begin");
            ulong any = (ulong)UnityEngine.Random.Range(1000, 99999);
            BeginWorld(Profile.Data.guided ? any : Opening.PickSeed(any));   // the very first prank is one of the best there are
        }

        void BeginWorld(ulong seed)
        {
            if (S.Shelf.Full) { ShowMakeRoom(seed); return; }
            CloseAllModals();
            S.NewGame(ScenarioDef.Sandbox, seed, guided: !Profile.Data.guided);
        }

        void GoOnWith(string place)
        {
            CloseAllModals();
            Audio?.Ui("begin");
            Veil("Remembering your world", S.LoadSteps(place));
        }

        static string Lately(DateTime seen)
        {
            if (seen.Year < 2000) return "";
            var day = seen.ToLocalTime().Date;
            int ago = (int)(DateTime.Now.Date - day).TotalDays;
            return ago <= 0 ? "played today" : ago == 1 ? "played yesterday" : ago < 14 ? $"played {ago} days ago" : "played " + day.ToString("d MMM", System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>One saved world: how far it has got, who lives there, and what can be done with it.</summary>
        VisualElement WorldCard(WorldShelf.Kept k, string button, Action go, bool main)
        {
            var facts = new List<string> { $"Year {SimTime.Year1(k.time)}, {SimTime.SeasonOf(k.time)} {SimTime.DayOfSeason(k.time)}" };
            if (k.people > 0) facts.Add(k.people + (k.people == 1 ? " person" : " people"));
            if (Lately(k.seen) is { Length: > 0 } lately) facts.Add(lately);
            var words = Div("world-words");
            words.Add(L(k.name, "world-name"));
            words.Add(L(string.Join("  ·  ", facts), "tiny"));
            var card = Div("card"); card.AddToClassList("world-card");
            if (main) card.AddToClassList("world-last");
            card.Add(words);
            card.Add(Btn(button, go, main ? "btn-primary" : "btn-ghost"));
            return card;
        }

        /// <summary>Nobody loses a village without having picked it.</summary>
        void ShowMakeRoom(ulong seed)
        {
            var dim = Modal("Who makes room?", out var b);
            b.Add(L("There is room for three villages of your own. The one you pick is gone for good. The other two stay as they are.", "small"));
            foreach (var k in S.Shelf.All.Where(k => k.village))
                b.Add(WorldCard(k, "Replace", () => { CloseAllModals(); Audio?.Ui("begin"); S.NewGame(ScenarioDef.Sandbox, seed, !Profile.Data.guided, k.place); }, false));
            b.Add(Btn("Keep all three", () => CloseModal(dim), "btn-primary"));
        }

        VisualElement Modal(string title, out VisualElement body, Action onClose = null, float width = 620)
        {
            S.SetModal(true);
            Show(_hud, false); // nothing of the HUD shows faintly behind a dimmed dialog
            _bannerLayer.Q(className: "codex-reveal")?.RemoveFromHierarchy();
            _bannerEl?.RemoveFromHierarchy();
            var dim = new VisualElement(); dim.AddToClassList("screen"); dim.AddToClassList("dim");
            var m = Panel("modal");
            m.style.width = width;
            Action shut = () => { CloseModal(dim); onClose?.Invoke(); };
            dim.userData = shut;    // for GoBack
            var head = Row(L(title, "h1"), Spacer(), IconBtn("close", shut, "Close", 14, "btn-ghost"));
            head.AddToClassList("modal-head");
            m.Add(head);
            var scroll = Scroll();
            body = new VisualElement();
            scroll.Add(body);
            scroll.AddToClassList("modal-scroll");
            m.Add(scroll);
            dim.Add(m);
            OpenPage(dim);
            return dim;
        }

        void CloseModal(VisualElement dim)
        {
            dim.RemoveFromHierarchy();
            if (_modal.childCount == 0) { S.SetModal(false); RestoreHud(); }
        }

        /// <summary>Escape, or the back button of a phone: closes whatever lies on top, one thing at a time.</summary>
        public void GoBack()
        {
            if (S.Busy || _veil != null || _adLayer.childCount > 0) return;    // those have buttons of their own, or end by themselves
            if (_modal.childCount > 0) { Audio?.Ui("select"); (_modal[_modal.childCount - 1].userData as Action)?.Invoke(); }
            else if (S.Mode == SessionMode.Menu) ToBackground();
            else if (PC.Active.HasValue) PC.Select(null);
            else if (_pick != null) ClosePick();
            else if (_timelineOpen) CloseTimeline();
            else if (_inspector.style.display == DisplayStyle.Flex) CloseInspector();
            else ShowPause();
        }

        /// <summary>Back on the title does what it does in every other app: the game waits in the background.</summary>
        static void ToBackground()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            player.GetStatic<AndroidJavaObject>("currentActivity")?.Call<bool>("moveTaskToBack", true);
#endif
        }

        void CloseAllModals()
        {
            _modal.Clear();
            S.SetModal(false);
            RestoreHud();
        }

        void ShowNewWorld()
        {
            var kept = S.Shelf.All;
            var dim = Modal(kept.Count > 0 ? "Your Worlds" : "A New World", out var b);
            foreach (var k in kept.Where(k => !k.over)) b.Add(WorldCard(k, "Go on", () => GoOnWith(k.place), k == S.Shelf.Latest));
            if (kept.Count > 0) b.Add(L("A NEW WORLD", "h2"));
            b.Add(L("Every seed grows a different valley of people: different names, temperaments, families and futures. The founding families of Thistlewick are always there.", "small"));
            var seed = new TextField("Seed") { value = UnityEngine.Random.Range(1000, 99999).ToString() };
            seed.AddToClassList("textfield");
            b.Add(seed);
            b.Add(Btn("Roll a random seed", () => seed.value = UnityEngine.Random.Range(1000, 999999).ToString(), "btn-ghost"));
            b.Add(Btn("Begin", () =>
            {
                ulong.TryParse(seed.value, out ulong s);
                if (s == 0) s = (ulong)Mathf.Abs(seed.value.GetHashCode()) + 1;
                BeginWorld(s);
                Audio?.Ui("begin");
            }, kept.Count > 0 ? "btn-ghost" : "btn-primary"));
            if (S.BonusUnlocked) // unlocked for this session only, by design
                b.Add(Btn(S.Shelf.Of(ScenarioDef.BonusFestival) != null ? "Start the Bonus World over" : "Play the Bonus World", () => { CloseAllModals(); S.NewGame(ScenarioDef.BonusFestival, 0); }, "btn-ghost"));
            else
                Offer(b, Placements.BonusWorld, "Unlock a Bonus World (ad)", () => Rewarded(Placements.BonusWorld, () => { S.BonusUnlocked = true; CloseModal(dim); ShowNewWorld(); Toast("Bonus World unlocked for this session."); }));
        }

        void ShowChallenges()
        {
            Modal("Challenges", out var b);
            foreach (var sc in ScenarioDef.All.Where(s => s.isChallenge))
            {
                var card = new VisualElement(); card.AddToClassList("card");
                int stars = PlayerPrefs.GetInt("goa_stars_" + sc.id, 0);
                var sr = Row();
                for (int i = 0; i < 3; i++) sr.Add(new UIIcon(i < stars ? "star" : "starEmpty", 16) { Tint = new Color(1f, 0.82f, 0.4f) });
                card.Add(Row(L(sc.title, "h2"), Spacer(), sr));
                card.Add(L(sc.subtitle, "gold"));
                card.Add(L(sc.briefing, "small"));
                var s2 = sc;
                var k = S.Shelf.Of(sc);
                bool half = k != null && !k.over;   // somebody was in the middle of it, or stayed on after winning
                if (half) card.Add(Btn($"Go on in year {SimTime.Year1(k.time)}", () => GoOnWith(k.place), "btn-primary"));
                card.Add(Btn(half ? "Start over" : "Begin", () => { CloseAllModals(); S.NewGame(s2, 0); Audio?.Ui("begin"); ShowBriefing(s2); }, half ? "btn-ghost" : "btn-primary"));
                b.Add(card);
            }
        }

        void ShowBriefing(ScenarioDef sc)
        {
            var dim = Modal(sc.title, out var b);
            b.Add(L(sc.briefing, "small"));
            b.Add(L("Tips", "h2"));
            if (sc.id == "forgotten_genius")
            {
                b.Add(L("· Tap Wren to follow her. She plays on the green most mornings and afternoons.", "tiny"));
                b.Add(L("· Old Ambrose Pell, the tinkerer, walks past the green toward the river around three each afternoon.", "tiny"));
                b.Add(L("· Corvin Hale, the travelling merchant, comes over the east bridge each morning. Tap him to see what he carries.", "tiny"));
                b.Add(L("· Things dropped on the ground are found by whoever notices them first. Curious people notice more.", "tiny"));
            }
            else b.Add(L("· One act only. Think about who will be where, and what they're carrying.", "tiny"));
            b.Add(Btn("Begin", () => { CloseModal(dim); if (sc.id == "forgotten_genius") GuideToWren(); }, "btn-primary"));
        }

        // ------------------------------------------------------------------ settings, consent, pause

        VisualElement _settings;

        void ShowSettings()
        {
            _settings = Modal("Settings", out var b);
            b.Add(L("AUDIO", "h2"));
            b.Add(SliderRow("Music", GameSettings.MusicVolume, v => { GameSettings.MusicVolume = v; Audio?.ApplyVolumes(); }));
            b.Add(SliderRow("Effects", GameSettings.SfxVolume, v => { GameSettings.SfxVolume = v; Audio?.ApplyVolumes(); }));
            b.Add(SliderRow("Ambience", GameSettings.AmbienceVolume, v => { GameSettings.AmbienceVolume = v; Audio?.ApplyVolumes(); }));
            b.Add(L("GRAPHICS", "h2"));
            var q = Row();
            string[] qn = { "Low", "Medium", "High" };
            for (int i = 0; i < 3; i++)
            {
                int qi = i;
                var btn = Btn(qn[i], () => { GameSettings.Quality = qi; Bootstrap.ApplyQuality(); ShowSettingsRefresh(); }, GameSettings.Quality == i ? "btn-on" : "btn-ghost");
                q.Add(btn);
            }
            b.Add(q);
            b.Add(L("Low leaves out the standing grass and some effects, for older phones.", "tiny"));
            b.Add(L("ACCESSIBILITY", "h2"));
            b.Add(ToggleRow("Camera follows the action", GameSettings.Cinematics, v => GameSettings.Cinematics = v));
            b.Add(ToggleRow("Reduce motion", GameSettings.ReduceMotion, v => GameSettings.ReduceMotion = v));
            b.Add(ToggleRow("News pop-ups (things you did not cause)", GameSettings.NewsPopups, v => GameSettings.NewsPopups = v));
            b.Add(ToggleRow("Larger text", GameSettings.LargeText, v => { GameSettings.LargeText = v; _root.EnableInClassList("large-text", v); }));
            b.Add(L("PRIVACY", "h2"));
            b.Add(ToggleRow("Share anonymous gameplay analytics", GameSettings.AnalyticsConsent, v => { GameSettings.AnalyticsConsent = v; Svc.Analytics.SetConsent(v); }));
            b.Add(ToggleRow("Personalised ads (on mobile)", GameSettings.PersonalizedAds, v => GameSettings.PersonalizedAds = v));
            b.Add(L("No personal information is collected. Analytics stay on this device in this build.", "tiny"));
            b.Add(L("PURCHASES", "h2"));
            bool adFree = Svc.Entitlements.Has(Products.RemoveAds);
            b.Add(L(adFree ? "Ad-free: interstitial ads are off. Optional rewarded ads remain available." : "Remove interstitial ads with a one-time purchase.", "small"));
            if (!adFree) b.Add(Btn($"Remove Ads - {Svc.Store.PriceLabel(Products.RemoveAds)}", () => Svc.BuyRemoveAds(r => { Toast(r == PurchaseResult.Success ? "Thank you! Interstitial ads are now off." : "Purchase: " + r); ShowSettingsRefresh(); }), "btn-primary"));
            b.Add(Btn("Restore purchases", () => { Svc.RestoreEntitlements(); Toast("Purchases restored."); ShowSettingsRefresh(); }, "btn-ghost"));
            b.Add(L($"Store: {Svc.Store.Name}. Ads: {Svc.Ads.ProviderName}. No real money or real ads are used in this build.", "tiny"));
            b.Add(L("ABOUT", "h2"));
            b.Add(L($"God of Accidents {Application.version}. Villagers from MakeHuman (MPFB2) with movements from Mesh2Motion, smoke by Kenney, ground detail from Poly Haven (all CC0). Lettering: Fredoka, Copyright 2016 The Fredoka Project Authors; the Gazette's name is drawn from Lobster Two, Copyright 2011 Pablo Impallari; both SIL Open Font License 1.1 (scripts.sil.org/OFL).", "tiny"));
            if (!DevTools.On) return;
            b.Add(L("DEVELOPER", "h2"));
            b.Add(Btn("Analytics dashboard", ShowAnalytics, "btn-ghost"));
        }

        /// <summary>The same page again with what has changed on it. A page that it was opened from stays where it is.</summary>
        void ShowSettingsRefresh() { _settings?.RemoveFromHierarchy(); ShowSettings(); }

        VisualElement SliderRow(string label, float value, Action<float> set)
        {
            var r = new VisualElement(); r.AddToClassList("slider-row");
            r.Add(L(label, "small"));
            var s = new Slider(0, 1) { value = value };
            s.RegisterValueChangedCallback(e => set(e.newValue));
            r.Add(s);
            return r;
        }

        /// <summary>A line with a switch at its end; the whole line can be tapped.</summary>
        VisualElement ToggleRow(string label, bool value, Action<bool> set)
        {
            var row = Div("switch-row");
            var words = L(label, "small", "switch-text");
            var track = Div("switch"); track.Add(Div("switch-knob"));
            row.Add(words); row.Add(track);
            row.Query<VisualElement>().ForEach(v => { if (v != row) v.pickingMode = PickingMode.Ignore; });
            row.EnableInClassList("switch-on", value);
            void Turn() { value = !value; row.EnableInClassList("switch-on", value); Audio?.Ui("click"); set(value); }
            row.RegisterCallback<ClickEvent>(_ => Turn());
            row.focusable = true;
            row.RegisterCallback<NavigationSubmitEvent>(e => { Turn(); e.StopPropagation(); });
            return row;
        }

        /// <summary>Comes on the title after the first game, or before the first ad somebody asks for. <paramref name="then"/>: what they were about to do.</summary>
        public void ShowConsent(Action then = null)
        {
            // however the page is closed, what the switches say is the answer
            void Answer() { GameSettings.ConsentAsked = true; Svc.Analytics.SetConsent(GameSettings.AnalyticsConsent); Svc.Ads.Initialize(); }
            var dim = Modal("Your choice", out var b, Answer, 560);
            b.Add(L("God of Accidents can record anonymous gameplay statistics (which powers are used, how challenges go) to help improve the game. Nothing that identifies you is collected.", "small"));
            b.Add(L("On phones the game is supported by optional ads. You can choose whether those ads may be personalised.", "small"));
            var a = ToggleRow("Share anonymous analytics", GameSettings.AnalyticsConsent, v => GameSettings.AnalyticsConsent = v);
            var p = ToggleRow("Allow personalised ads (mobile)", GameSettings.PersonalizedAds, v => GameSettings.PersonalizedAds = v);
            b.Add(a); b.Add(p);
            b.Add(Btn("Continue", () => { Answer(); CloseModal(dim); then?.Invoke(); }, "btn-primary"));
            b.Add(L("You can change these any time in Settings.", "tiny"));
        }

        void ShowPause()
        {
            if (S.Round != null) { ShowRushPause(); return; }
            bool lying = _root.ClassListContains("compact") && !_root.ClassListContains("portrait");
            var dim = Modal("Paused", out var b, null, lying ? 640 : 420);
            b.AddToClassList("pause-grid");
            S.SaveSoon();
            b.Add(Btn("Resume", () => CloseModal(dim), "btn-primary"));
            // optional rewarded ads live here too (on phones they are not in the HUD); they never gate play
            if (EnergyAd) Offer(b, Placements.ExtraEnergy, "+3 divine energy  (watch ad)", () => { CloseModal(dim); AdEnergy(); });
            if (GlimpseAd) Offer(b, Placements.GlimpseOfFuture, "Glimpse the future  (watch ad)", () => { CloseModal(dim); AdGlimpse(); });
            b.Add(Btn("Timelines", () => { CloseModal(dim); OpenTimeline(); }, "btn-ghost"));
            b.Add(Btn("Codex", () => { CloseModal(dim); ShowCodex(); }, "btn-ghost"));
            b.Add(Btn("Settings", () => { CloseModal(dim); ShowSettings(); }, "btn-ghost"));
            b.Add(Btn("Main menu", () => { CloseAllModals(); S.ReturnToMenu(); }, "btn-ghost"));
            bool toys = S.World != null && S.World.Mischief;
            b.Add(L("Your world saves itself.", "small"));
            b.Add(L(_fingers ? $"Drag to look around · pinch to zoom · turn with two fingers · {(toys ? "hold anything loose to push or throw it" : "push a pebble with your finger, or tap a glowing marker")} · tap somebody to meet them"
                : $"Drag to look around · right-drag to turn · wheel to zoom · {(toys ? "hold anything loose to push or throw it · 1-3 powers · 6 miracle" : "1-5 powers")} · Space pause · F1-F6 speed · T history", "tiny"));
        }

        void ShowCodex()
        {
            var dim = Modal("Codex of Accidents", out var b);
            var about = Div("codex-about");
            dim.Q(className: "modal").Insert(1, about);     // stays in view while the medals scroll
            VisualElement chosen = null;
            void Tell(Codex.Entry e, VisualElement medal)
            {
                chosen?.RemoveFromClassList("medal-on"); chosen = medal; medal.AddToClassList("medal-on");
                bool found = Codex.IsFound(e.id);
                about.Clear();
                about.Add(Medal(e, 62));
                var words = Div("codex-words"); about.Add(words);
                words.Add(L(found ? e.title : "Not found yet", "codex-name"));
                words.Add(L(found ? e.blurb : "Hint: " + e.hint, "small"));
            }
            b.Add(L($"{Codex.FoundCount} of {Codex.All.Length} found. They only count when you started it.", "small"));
            var track = Div("codex-track"); var fill = Div("codex-fill"); track.Add(fill); b.Add(track);
            fill.style.width = new Length(100f * Codex.FoundCount / Codex.All.Length, LengthUnit.Percent);
            Action first = null, last = null;
            foreach (bool prank in new[] { true, false })
            {
                int have = Codex.All.Count(e => e.prank == prank && Codex.IsFound(e.id)), of = Codex.All.Count(e => e.prank == prank);
                b.Add(L($"{(prank ? "MISCHIEF" : "CONSEQUENCES")}  ·  {have}/{of}", "h2"));
                var sheet = Div("codex-sheet"); b.Add(sheet);
                foreach (var e in Codex.All)
                {
                    if (e.prank != prank) continue;
                    var entry = e;
                    bool found = Codex.IsFound(e.id);
                    var cell = Div("codex-cell"); sheet.Add(cell);
                    var medal = Medal(e, 62); cell.Add(medal);
                    cell.Add(L(found ? e.title : "?", "codex-label"));
                    if (Codex.IsNew(e.id)) cell.Add(L("NEW", "codex-new"));
                    cell.RegisterCallback<ClickEvent>(_ => { Audio?.Ui("select"); Tell(entry, medal); });
                    if (!found) first ??= () => Tell(entry, medal); else last = () => Tell(entry, medal);
                }
            }
            (first ?? last)?.Invoke();      // something to look for next
            Codex.Seen();
        }

        /// <summary>A round medal with the picture of a codex entry; only its outline while it has not been found.</summary>
        static VisualElement Medal(Codex.Entry e, float size)
        {
            bool found = Codex.IsFound(e.id);
            var m = Div("medal", found ? e.prank ? "medal-prank" : "medal-deed" : "medal-none");
            m.style.width = size; m.style.height = size;
            m.style.borderTopLeftRadius = m.style.borderTopRightRadius = m.style.borderBottomLeftRadius = m.style.borderBottomRightRadius = size / 2;
            m.Add(new UIIcon(Codex.Icon(e.id), size * 0.58f) { Silhouette = !found, Tint = found ? new Color(1f, 0.88f, 0.60f) : new Color(0.30f, 0.255f, 0.35f) });
            return m;
        }

        void ShowAnalytics()
        {
            Modal("Analytics (this device)", out var b);
            var a = Svc.Analytics;
            b.Add(L(a.Consent ? $"Session {a.SessionId} · consent given" : "Analytics consent not given - nothing is being recorded.", "small"));
            b.Add(L($"Estimated ad revenue this session (mock eCPM): ${a.EstimatedRevenueUsd:0.0000}", "gold"));
            foreach (var kv in a.Counters.OrderByDescending(k => k.Value)) b.Add(Row(L(kv.Key, "small"), Spacer(), L(kv.Value.ToString(), "small", "whole")));
            foreach (var kv in a.RevenueByPlacement) b.Add(Row(L("revenue · " + kv.Key, "tiny"), Spacer(), L($"${kv.Value:0.0000}", "tiny", "whole")));
            b.Add(L("Events are written to goa_analytics.jsonl in the app's data folder. See docs/MONETIZATION.md for provider integration.", "tiny"));
        }

        // ------------------------------------------------------------------ results, glimpse

        void ShowResults(ChallengeStatus c)
        {
            bool won = c.state == ChallengeState.Won;
            Audio?.TurningPoint(won);
            void LookAround() { S.ContinueAfterResults(); LookHome(1.4f); }
            // on to another world: the place for a break, if one is due
            void Leave(Action next) { if (!Svc.Ads.TryShowInterstitial(Placements.AfterChallengeResults, _ => next())) next(); }
            var dim = Modal(won ? "History, Rewritten" : "History Holds", out var b, LookAround, 640);
            var stars = Row();
            if (won) for (int i = 0; i < 3; i++) stars.Add(new UIIcon(i < c.stars ? "star" : "starEmpty", 34) { Tint = new Color(1f, 0.82f, 0.4f) });
            b.Add(stars);
            b.Add(L(c.headline, "h1"));
            b.Add(L(c.detail, "small"));
            if (won && c.winningEventId >= 0)
            {
                b.Add(L("THE CHAIN YOU SET IN MOTION", "h2"));
                foreach (var e in S.World.Ledger.PrimaryChain(c.winningEventId))
                {
                    var node = new VisualElement(); node.AddToClassList("chain-node");
                    if (e.IsIntervention) node.AddToClassList("chain-root");
                    node.Add(L(e.title, "small")); node.Add(L(SimTime.FormatShort(e.time), "tiny"));
                    b.Add(node);
                }
            }
            var row = Row();
            row.AddToClassList("wrap");
            if (won)
            {
                row.Add(Btn(S.HasSave ? "Back to my village" : "Start my own village", () => Leave(() => { if (S.HasSave) GoOnWith(null); else PlayAny(); }), "btn-primary"));
                row.Add(Btn("Look around", () => { CloseModal(dim); LookAround(); }, "btn-ghost"));
            }
            else
            {
                if (S.Timeline.World.InterventionCount > 0)
                    Offer(row, Placements.SecondChance, "Second Chance (ad)", () => Rewarded(Placements.SecondChance, () => { CloseModal(dim); Veil("Folding time back", S.SecondChanceSteps(), canStop: false); }));
                row.Add(Btn("Try again", () => Leave(() => { CloseModal(dim); S.Retry(); }), "btn-primary"));
            }
            row.Add(Btn("Open the timeline", () => { CloseModal(dim); S.ContinueAfterResults(); S.SetSpeed(0); OpenTimeline(); }, "btn-ghost"));
            row.Add(Btn("Main menu", () => { CloseAllModals(); S.ReturnToMenu(); }, "btn-ghost"));
            b.Add(row);
        }

        void ShowGlimpse(Counterfactual.Glimpse g, PlayerInput input, Vector3 at)
        {
            var dim = Modal("A Glimpse of What May Be", out var b, () => S.SetModal(false));
            if (!g.valid) { b.Add(L(g.error, "small")); return; }
            b.Add(L($"Looking two years ahead, comparing a world where you act now with one where you don't:", "small"));
            b.Add(L("WOULD HAPPEN", "h2"));
            foreach (var e in g.newEvents.Where(e => e.magnitude >= 1).Take(10)) b.Add(L($"· {SimTime.FormatShort(e.time)}  {e.title}", "small"));
            if (g.newEvents.Count == 0) b.Add(L("Nothing of note. The ripple fades.", "tiny"));
            if (g.preventedEvents.Count > 0)
            {
                b.Add(L("WOULD NO LONGER HAPPEN", "h2"));
                foreach (var e in g.preventedEvents.Where(e => e.magnitude >= 1).Take(6)) b.Add(L($"· {SimTime.FormatShort(e.time)}  {e.title}", "small"));
            }
            b.Add(L("The future is certain only if nothing else changes - and you may change it again.", "tiny"));
            b.Add(Row(
                Btn("Do it", () => { CloseModal(dim); S.ActNow(input); }, "btn-primary"),
                Btn("Hold back", () => CloseModal(dim), "btn-ghost")));
        }

        // ------------------------------------------------------------------ timeline screen

        VisualElement _timelineScreen;

        void OpenTimeline()
        {
            if (S.World == null || S.Mode == SessionMode.Menu) return;
            _timelineOpen = true;
            Show(_hud, false); // nothing of the HUD shows through the Web of History
            S.SetModal(true);
            _overlay.Clear();
            var scr = new VisualElement(); scr.AddToClassList("timeline-screen");
            var head = new VisualElement(); head.AddToClassList("timeline-head");
            head.Add(L(_root.ClassListContains("compact") ? "WEB OF HISTORY" : "THE WEB OF HISTORY", "h1"));
            head.Add(Spacer());
            for (int i = 0; i < S.Timelines.Count; i++)
            {
                int idx = i;
                head.Add(Btn(S.Timelines[i].Name, () => { S.SwitchTimeline(idx); OpenTimeline(); }, i == S.ActiveIndex ? "btn-on" : "btn-ghost"));
            }
            if (!S.CanBranch) Offer(head, Placements.TimelineExperiment, "+ timeline (ad)", () => Rewarded(Placements.TimelineExperiment, () => { S.EarnTimeline(); Toast("A new alternate timeline is available."); OpenTimeline(); }));
            // the close button is pinned in its own corner (inside the safe area), never pushed off a narrow screen
            scr.Add(head);
            _graph = new TimelineGraph();
            _graph.AddToClassList("timeline-graph");
            _graph.style.position = Position.Absolute;
            _graph.SetWorld(S.World);
            // held upright, the names of three or four timelines need a second row, and the web begins below it
            head.RegisterCallback<GeometryChangedEvent>(_ => { if (_root.ClassListContains("portrait")) _graph.style.top = Mathf.Max(96, head.layout.yMax + 2); else _graph.style.top = StyleKeyword.Null; });
            scr.Add(_graph);
            var side = Panel("timeline-side");
            side.style.position = Position.Absolute;
            var pages = Scroll(); pages.AddToClassList("modal-scroll");
            side.Add(pages);
            _timelineSide = new VisualElement();        // what is in the panel can be longer than the panel
            pages.Add(_timelineSide);
            scr.Add(side);
            _timelineScreen = scr;
            _overlay.Add(scr);
            _graph.OnSelect += TimelineSelect;
            var close = IconBtn("close", CloseTimeline, "Close  (T)", 16, "timeline-close");
            scr.Add(close);
            TimelineCompare();
        }

        void CloseTimeline()
        {
            _timelineOpen = false;
            RestoreHud();
            _overlay.Clear();
            S.SetModal(false);
        }

        void TimelineSelect(SimEvent e)
        {
            Audio?.Ui("select");
            _timelineSide.Clear();
            _timelineScreen?.RemoveFromClassList("timeline-idle");
            var w = S.World;
            _timelineSide.Add(L(e.title, "h1"));
            _timelineSide.Add(L(Fmt(e.time), "gold"));
            _timelineSide.Add(L(e.detail, "small"));
            var acts = Row(
                Btn("Show me", () => { CloseTimeline(); ShowEvent(e); if (e.hasPos) Rig.FocusOn(TerrainBuilder.Ground(e.pos), 30, 1.4f); }, "btn-primary"),
                Btn("Replay", () => { CloseTimeline(); Veil("Rewinding time", S.ReplaySteps(e)); }, "btn-ghost"),
                Btn("What if...", () => { CloseTimeline(); Veil("Splitting the timeline", S.BranchSteps(Math.Max(World.StartTime, e.time - SimTime.Hour))); }, S.CanBranch ? "btn-ghost" : "btn-disabled"));
            acts.AddToClassList("timeline-acts");
            _timelineSide.Add(acts);
            var before = w.Ledger.PrimaryChain(e.id).Where(c => c.id != e.id).ToList();
            if (before.Count > 0) _timelineSide.Add(L("HOW IT CAME TO PASS", "h2"));
            else if (!e.IsIntervention) _timelineSide.Add(L("Nobody's doing. Some things simply happen.", "tiny"));
            foreach (var c in before.Skip(before.Count - 8)) Line(c);
            var after = CameOf(w, e, 6, out int all);
            if (after.Count > 0) _timelineSide.Add(L("WHAT CAME OF IT", "h2"));
            foreach (var d in after) Line(d);
            if (all > after.Count) _timelineSide.Add(L(all - after.Count == 1 ? "and one thing more" : "and " + N(all - after.Count) + " things more", "tiny"));

            void Line(SimEvent x)
            {
                var row = Row(L(x.title, x.IsIntervention ? "gold" : "small"), Spacer(), L(When(x.time, e.time), "tiny", "whole"));
                row.AddToClassList("chron-row");
                row.RegisterCallback<ClickEvent>(_ => { _graph.Select(x.id); TimelineSelect(x); });
                _timelineSide.Add(row);
            }
        }

        /// <summary>The hour for what happened on the same day, the date for the rest.</summary>
        static string When(long t, long near) =>
            SimTime.DayIndex(t) != SimTime.DayIndex(near) ? SimTime.FormatShort(t) : $"{t % SimTime.Day / SimTime.Hour:00}:{t % SimTime.Hour / SimTime.Minute:00}";

        /// <summary>The biggest things that came of this, in the order in which they happened, and how many there were in all.</summary>
        static List<SimEvent> CameOf(World w, SimEvent e, int most, out int all)
        {
            var d = w.Ledger.Descendants(e.id);
            all = d.Count;
            return d.OrderByDescending(x => x.magnitude).ThenBy(x => x.time).Take(most).OrderBy(x => x.time).ToList();
        }

        void TimelineCompare()
        {
            _timelineSide.Clear();
            _timelineSide.Add(L("COMPARE HISTORIES", "h1"));
            _timelineScreen?.EnableInClassList("timeline-idle", S.Timelines.Count < 2);    // little to say: the web itself gets the room
            _timelineSide.Add(L("Tap a dot to see what caused it and what came of it. The gold band is your doing, the blue one everybody else's. " +
                (_fingers ? "Pinch to zoom in, and more dots appear." : "Zoom in with the wheel, and more dots appear."), "small"));
            if (S.Timelines.Count > 1)
            {
                var other = S.Timelines[S.ActiveIndex == 0 ? 1 : 0];
                CompareBlock(S.Timeline.World, other.World, S.Timeline.Name, other.Name);
            }
            _timelineSide.Add(Btn("Compare with a world where you never acted", () => Veil("Imagining a world without you", NeverActedSteps()), "btn-ghost", "btn-wrap"));
        }

        IEnumerable<Progress> NeverActedSteps()
        {
            var again = S.Timeline.Again(new List<PlayerInput>(), S.World.Time);
            while (!again.Done) { again.Step(); yield return again.Progress; }
            CompareBlock(S.World, again.World, S.Timeline.Name, "Untouched");
        }

        void CompareBlock(World a, World bw, string an, string bn)
        {
            var cmp = Counterfactual.Compare(a, bw, 3);
            _timelineScreen?.RemoveFromClassList("timeline-idle");
            var box = new VisualElement(); box.AddToClassList("card");
            box.Add(Row(Spacer(), L(an, "gold"), L("   vs   ", "tiny", "whole"), L(bn, "small")));
            void Pair(string what, string values, string size) => box.Add(Row(L(what, "small", "whole"), Spacer(), L(values, size, "value")));
            Pair("Souls", $"{cmp.popA}   ·   {cmp.popB}", "small");
            Pair("Age", $"{World.EraName(cmp.eraA)}   ·   {World.EraName(cmp.eraB)}", "tiny");
            Pair("Inventions", $"{cmp.techsA}   ·   {cmp.techsB}", "small");
            Pair("Elder", $"{cmp.elderA}   ·   {cmp.elderB}", "tiny");
            Pair("Prosperity", $"{(int)(cmp.prosperityA * 100)}%   ·   {(int)(cmp.prosperityB * 100)}%", "small");
            box.Add(L($"Only in {an}:", "h2"));
            foreach (var e in cmp.onlyInA.Take(8)) box.Add(L("· " + e.title, "tiny"));
            if (cmp.onlyInA.Count == 0) box.Add(L("(nothing major)", "tiny"));
            box.Add(L($"Only in {bn}:", "h2"));
            foreach (var e in cmp.onlyInB.Take(6)) box.Add(L("· " + e.title, "tiny"));
            if (cmp.onlyInB.Count == 0) box.Add(L("(nothing major)", "tiny"));
            _timelineSide.Add(box);
        }

        // ------------------------------------------------------------------ mock ad presenter

        void PresentMockAd(string placement, AdFormat format, Action<AdResult, bool> done)
        {
            S.SetModal(true);
            var scr = new VisualElement(); scr.AddToClassList("ad-screen");
            scr.Add(L("TEST AD", "ad-test"));
            scr.Add(L("Development build - this is not a real advertisement and earns nothing.", "small"));
            scr.Add(L(format == AdFormat.Rewarded ? "Reward: " + Rewards.Describe(Svc.Ads.Config.Get(placement)?.rewardId) : "Interstitial at a natural break", "gold"));
            var count = L("", "h1");
            scr.Add(count);
            bool finished = false;
            void Finish(AdResult r, bool earned)
            {
                if (finished) return;
                finished = true;
                scr.RemoveFromHierarchy();
                S.SetModal(_modal.childCount > 0 || _timelineOpen); // whatever was open before the ad still is
                done(r, earned);
            }
            var claim = Btn("Claim reward", () => Finish(AdResult.Completed, true), "btn-primary");
            var close = Btn(format == AdFormat.Rewarded ? "Close (no reward)" : "Skip", () => Finish(format == AdFormat.Rewarded ? AdResult.Skipped : AdResult.Completed, false), "btn-ghost");
            Show(claim, false);
            scr.Add(Row(close, claim));
            _adLayer.Add(scr);
            int seconds = format == AdFormat.Rewarded ? 5 : 3;
            float endAt = Time.unscaledTime + seconds;
            _adTick = () =>
            {
                if (finished) return true;
                int left = Mathf.CeilToInt(endAt - Time.unscaledTime);
                count.text = left > 0 ? left.ToString() : "";
                if (left > 0) return false;
                if (format == AdFormat.Rewarded) { Show(claim, true); return true; }
                Finish(AdResult.Completed, false);
                return true;
            };
        }

        Func<bool> _adTick;

        // ------------------------------------------------------------------ tutorial

        int _tutorialStep;

        void Tutorial()
        {
            if (GameSettings.TutorialDone || S.Mode != SessionMode.Playing) return;
            string[] steps =
            {
                "You are an invisible god. You cannot command anyone, but you can arrange tiny accidents.",
                "Push a pebble into someone's path with your finger. Or choose a power at the bottom, then tap a glowing target: Gust bends the wind, Distract stops a villager with a glimmer, Beckon calls one person to another, and Drop sends the crow.",
                "Tap any villager to see their life, traits and memories. Everything you cause is remembered in the Web of History.",
            };
            if (_tutorialStep >= steps.Length) { GameSettings.TutorialDone = true; return; }
            var p = Panel();
            p.AddToClassList("tutorial");
            p.Add(L(steps[_tutorialStep], "small"));
            p.Add(Row(Spacer(), Btn(_tutorialStep == steps.Length - 1 ? "Begin" : "Next", () =>
            {
                p.RemoveFromHierarchy();
                _tutorialStep++;
                Tutorial();
            }, "btn-primary"), Btn("Skip", () => { p.RemoveFromHierarchy(); GameSettings.TutorialDone = true; }, "btn-ghost")));
            _hud.Add(p);
        }
    }
}
