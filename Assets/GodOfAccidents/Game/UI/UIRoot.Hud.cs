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
        static readonly (PowerType p, string icon, string name)[] PowerDefs =
        {
            (PowerType.Nudge, "nudge", "Nudge"), (PowerType.Gust, "gust", "Gust"), (PowerType.Distract, "distract", "Distract"), (PowerType.Beckon, "beckon", "Beckon"), (PowerType.Drop, "drop", "Drop"),
        };


        /// <summary>An entry there is no room for is left out, rather than cut in half; and without any, the heading goes, too.</summary>
        void FitChronicle()
        {
            float room = _chronicle.contentRect.yMax - _chronicleList.layout.y + 1;
            if (float.IsNaN(room)) return;
            bool any = false;
            foreach (var row in _chronicleList.Children())
            {
                bool fits = row.layout.yMax <= room;
                any |= fits;
                row.style.visibility = fits ? new StyleEnum<Visibility>(StyleKeyword.Null) : Visibility.Hidden;
            }
            _chronicle.style.visibility = any ? new StyleEnum<Visibility>(StyleKeyword.Null) : Visibility.Hidden;    // (it keeps its place, and so it is asked again)
        }

        void BuildHud()
        {
            // ---------- top bar
            var top = new VisualElement(); top.AddToClassList("topbar"); top.pickingMode = PickingMode.Ignore;
            var chips = new VisualElement(); chips.AddToClassList("chips"); chips.pickingMode = PickingMode.Ignore;
            var eraChip = Chip(out _era, "era"); eraChip.style.flexDirection = FlexDirection.Column; eraChip.style.alignItems = Align.FlexStart;
            eraChip.AddToClassList("chip-era");
            // on compact screens the other chips fold away; tapping the clock opens them
            eraChip.RegisterCallback<ClickEvent>(_ => { _hud.ToggleInClassList("chips-open"); Audio?.Ui("select"); });
            _clock = L("", "clock"); eraChip.Add(_clock);
            chips.Add(eraChip);
            chips.Add(Chip(out _weather));
            chips.Add(Chip(out _pop));
            chips.Add(Chip(out _food));
            var wealth = Chip(out _prosperity); wealth.AddToClassList("chip-wealth");
            chips.Add(wealth);
            top.Add(chips);

            var right = new VisualElement(); right.AddToClassList("timebar");
            var tb = Panel("panel-soft"); tb.style.flexDirection = FlexDirection.Row; tb.style.alignItems = Align.Center;
            string[] icons = { "pause", "play1", "play2", "play3", "play4", "ages" };
            for (int i = 0; i < icons.Length; i++)
            {
                int idx = i;
                var b = IconBtn(icons[i], () => S.SetSpeed(idx), GameSession.SpeedNames[i] + $"  (F{i + 1})", 16, "timebtn");
                if (i == 2 || i >= 4) b.AddToClassList("speed-extra");
                _speedButtons.Add((b, i));
                tb.Add(b);
            }
            _speedName = L("", "small"); _speedName.style.width = 64; _speedName.style.marginLeft = 4;
            tb.Add(_speedName);
            right.Add(tb);
            right.Add(IconBtn("timeline", OpenTimeline, "Timeline of causes  (T)", 20, "timebtn"));
            right.Add(IconBtn("book", ShowCodex, "Codex of accidents", 20, "timebtn"));
            right.Add(IconBtn("menu", ShowPause, "Menu  (Esc)", 18, "timebtn"));
            top.Add(right);
            _hud.Add(top);

            // ---------- portrait top bar: its own two-row layout, not the landscape bar squeezed
            // row 1: a short clock (tap for the vale's vital signs); row 2: at most four 46px buttons with 8px gaps
            var pbar = new VisualElement(); pbar.AddToClassList("pbar"); pbar.pickingMode = PickingMode.Ignore;
            var pclockChip = new VisualElement(); pclockChip.AddToClassList("pbar-clock");
            _pclock = L("", "clock"); _pspeed = L("", "pbar-speed");
            pclockChip.Add(_pclock); pclockChip.Add(_pspeed);
            pclockChip.RegisterCallback<ClickEvent>(_ =>
            {
                var w = S.World; if (w == null) return;
                Audio?.Ui("select");
                Toast($"{_weather.text}  ·  {_pop.text}  ·  {_food.text}  ·  {_prosperity.text}");
            });
            pbar.Add(pclockChip);
            var prow = new VisualElement(); prow.AddToClassList("pbar-row"); prow.pickingMode = PickingMode.Ignore;
            _pplay = IconBtn("pause", () => S.TogglePause(), "Pause / play", 18, "pbtn");
            _pfast = IconBtn("play3", () => S.SetSpeed(S.SpeedIndex >= GameSession.Speeds.Length - 1 ? 1 : Mathf.Max(1, S.SpeedIndex + 1)), "Faster (cycles)", 18, "pbtn");
            prow.Add(_pplay);
            prow.Add(_pfast);
            prow.Add(IconBtn("menu", ShowPause, "Menu: history, codex, settings", 18, "pbtn"));
            pbar.Add(prow);
            _hud.Add(pbar);

            // ---------- objective
            var leftCol = new VisualElement { pickingMode = PickingMode.Ignore };
            leftCol.AddToClassList("leftcol");
            leftCol.Add(BuildTicket());
            leftCol.Add(BuildDrawerTabs());
            _hud.Add(leftCol);
            _objective = Panel("objective");
            _objHead = L("", "small");
            _objSteps = new VisualElement();
            var objTitle = L("", "h2"); objTitle.name = "objTitle";
            _objective.Add(objTitle);
            // (a long hint, or five steps with larger text, are higher than a phone held sideways)
            var goals = Scroll();
            goals.Add(_objHead);
            goals.Add(_objSteps);
            _objective.Add(goals);
            _skipBtn = Btn("Skip ahead to the next milestone", () => Veil("Years pass in the vale", S.SkipSteps()), "btn-ghost", "btn-wrap");
            _skipBtn.style.marginTop = 6;
            Show(_skipBtn, false);
            goals.Add(_skipBtn);
            var goalsPane = new VisualElement { pickingMode = PickingMode.Ignore }; goalsPane.AddToClassList("pane-goals");
            goalsPane.Add(_objective);
            leftCol.Add(goalsPane);

            // ---------- power bar
            var bar = new VisualElement(); bar.AddToClassList("powerbar"); bar.pickingMode = PickingMode.Ignore;
            var energy = Panel("energy");
            energy.Add(new UIIcon("energy", 16));
            var track = new VisualElement(); track.AddToClassList("energy-track");
            _energyFill = new VisualElement(); _energyFill.AddToClassList("energy-fill");
            track.Add(_energyFill);
            energy.Add(track);
            _energyText = L("", "energy-text");
            energy.Add(_energyText);
            energy.tooltip = "Divine energy. Every act costs one or two, and it comes back by itself.";
            _energyAdBtn = Btn("+3 (ad)", AdEnergy, "btn-ad", "energy-more"); // offered only when it would really help
            _energyAdBtn.tooltip = "+3 energy for watching an ad";
            energy.Add(_energyAdBtn);
            bar.Add(energy);

            foreach (var (p, icon, name) in PowerDefs)
            {
                var pb = new VisualElement(); pb.AddToClassList("power");
                pb.Add(new UIIcon(icon, 34));
                pb.Add(_powerNames[p] = L(name, "power-name"));
                var cost = new VisualElement(); cost.AddToClassList("power-cost");
                for (int d = 0; d < (int)World.CostOf(p); d++) { var dot = new VisualElement(); dot.AddToClassList("power-cost-dot"); cost.Add(dot); }
                pb.Add(cost);
                var pp = p;
                pb.RegisterCallback<ClickEvent>(_ => { Audio?.Ui("select"); PC.Select(pp); RefreshPowers(); });
                pb.RegisterCallback<PointerEnterEvent>(_ => Audio?.Ui("hover"));
                pb.tooltip = PowerController.HintFor(p);
                _powerButtons[p] = pb;
                bar.Add(pb);
            }
            _hud.Add(bar);

            // ---------- chronicle
            _chronicle = Panel("chronicle");
            _chronicle.Add(L("CHRONICLE", "h2"));
            _chronicleList = new VisualElement();
            _chronicle.Add(_chronicleList);
            _chronicle.RegisterCallback<GeometryChangedEvent>(_ => FitChronicle());
            _chronicleList.RegisterCallback<GeometryChangedEvent>(_ => FitChronicle());
            var chronPane = new VisualElement { pickingMode = PickingMode.Ignore }; chronPane.AddToClassList("pane-chron");
            chronPane.Add(_chronicle);
            leftCol.Add(chronPane);

            // ---------- inspector
            _inspector = Panel("inspector");
            _inspectorTitle = L("", "h1");
            var head = Row(_inspectorTitle, Spacer(), IconBtn("close", CloseInspector, "Close", 14, "btn-ghost"));
            head.AddToClassList("modal-head");
            _inspector.Add(head);
            var scroll = Scroll();
            _inspectorBody = new VisualElement();
            scroll.Add(_inspectorBody);
            scroll.AddToClassList("modal-scroll");
            _inspector.Add(scroll);
            Show(_inspector, false);
            _hud.Add(_inspector);

            // ---------- replay bar
            _replayBar = Panel();
            _replayBar.style.position = Position.Absolute; _replayBar.style.top = 70; _replayBar.style.left = new Length(30, LengthUnit.Percent); _replayBar.style.right = new Length(30, LengthUnit.Percent);
            _replayBar.style.flexDirection = FlexDirection.Row; _replayBar.style.alignItems = Align.Center;
            _replayLabel = L("REPLAY", "gold");
            _replayBar.Add(_replayLabel);
            _replayBar.Add(Spacer());
            _replayBar.Add(Btn("Return to the present", () => S.ExitReplay(), "btn-primary"));
            Show(_replayBar, false);
            _hud.Add(_replayBar);

            _floatName = L("", "tag");
            _floatName.style.position = Position.Absolute;
            _floatName.style.width = 80; _floatName.style.unityTextAlign = TextAnchor.MiddleCenter;
            _floatName.pickingMode = PickingMode.Ignore;
            _floating.Add(_floatName);
        }

        VisualElement Chip(out Label label, string cls = null)
        {
            var c = new VisualElement(); c.AddToClassList("chip");
            label = L("", cls ?? "small");
            c.Add(label);
            return c;
        }

        void RefreshHud()
        {
            var w = S.World;
            if (w == null) return;
            long t = (long)S.DisplayTime;
            _era.text = World.EraName(w.Era).ToUpperInvariant();
            int hr = (int)SimTime.HourOfDay(t), mn = (int)((t % SimTime.Hour) / SimTime.Minute);
            bool portrait = _root.ClassListContains("portrait");
            _clock.text = portrait
                ? $"Y{SimTime.Year1(t)} · {SimTime.SeasonOf(t).ToString().Substring(0, 3)} {SimTime.DayOfSeason(t)} · {hr:00}:{mn:00}"
                : $"Year {SimTime.Year1(t)} · {SimTime.SeasonOf(t)} {SimTime.DayOfSeason(t)} · {hr:00}:{mn:00}";
            var atmo = S.View != null ? S.View.Atmosphere : null;
            _weather.text = (atmo != null && !string.IsNullOrEmpty(atmo.WeatherLabel) ? atmo.WeatherLabel : w.Weather.ToString()) + (w.WindStrength > 0.7f ? " · windy" : "");
            _pop.text = $"{w.Population} souls";
            _food.parent.tooltip = $"{w.DaysOfFood:0} days of food in store" + (w.FoodPrice > 2 ? $", bread at {w.FoodPrice:0.0}x its usual price" : "");
            _prosperity.parent.tooltip = "Prosperity of the vale";
            _food.text = $"Food {w.DaysOfFood:0}d" + (w.FoodPrice > 2 ? " · dear" : "");
            _prosperity.text = $"Wealth {(int)(w.Prosperity * 100)}%";
            foreach (var (b, idx) in _speedButtons) b.EnableInClassList("btn-on", idx == S.SpeedIndex);
            _speedName.text = GameSession.SpeedNames[S.SpeedIndex];
            if (_pclock != null)
            {
                _pclock.text = $"Y{SimTime.Year1(t)} · {SimTime.SeasonOf(t).ToString().Substring(0, 3)} {SimTime.DayOfSeason(t)} · {hr:00}:{mn:00}";
                _pspeed.text = GameSession.SpeedNames[S.SpeedIndex];
                (_pplay.Q<UIIcon>())?.Set(S.SpeedIndex == 0 ? "play1" : "pause");
                _pfast.EnableInClassList("btn-on", S.SpeedIndex >= 2);
            }
            RefreshPowers();
            float max = w.Scenario.maxEnergy;
            _energyFill.style.width = new Length(Mathf.Clamp01(w.Energy / Mathf.Max(1, max)) * 100, LengthUnit.Percent);
            int acts = w.Scenario.maxInterventions - w.InterventionCount;
            string cap = w.Scenario.maxInterventions > 0 ? $"  ·  {acts} act{(acts == 1 ? "" : "s")} left" : "";
            _energyText.text = $"{Mathf.FloorToInt(w.Energy + 0.001f)}/{max:0}{cap}"; // rounded down: 1.6 cannot pay for a 2
            Show(_energyAdBtn, w.Energy < 2f && EnergyAd);
            foreach (var kv in _powerButtons)
                kv.Value.EnableInClassList("btn-disabled", w.Energy + 1e-3f < World.CostOf(kv.Key) || (w.Scenario.maxInterventions > 0 && w.InterventionCount >= w.Scenario.maxInterventions));

            if (S.Timeline != null && S.Challenge != null && S.Challenge.steps.Count > 0)
            {
                var c = S.Challenge;
                bool challenge = S.Timeline.Scenario.isChallenge;
                int doneCount = 0, sig = c.headline == null ? 17 : c.headline.GetHashCode();
                foreach (var st in c.steps) { if (st.done) doneCount++; sig = sig * 31 + st.text.GetHashCode() * 2 + (st.done ? 1 : 0); }
                sig = sig * 31 + (int)c.state;
                if (sig == _goalSig) return;
                _goalSig = sig;
                bool allDone = !challenge && doneCount == c.steps.Count;
                _objHead.text = allDone ? "Everything on the list is done. There are new tasks under Today every day, and every new world is different." : c.headline;
                _objective.Q<Label>("objTitle").text = challenge ? S.Timeline.Scenario.title.ToUpperInvariant()
                    : $"{(allDone ? "ALL GOALS" : doneCount < 7 ? "FIRST STEPS" : "BIGGER DREAMS")}  ·  {doneCount}/{c.steps.Count}";
                if (!challenge && _goalsDone >= 0 && doneCount > _goalsDone)
                    foreach (var st in c.steps) if (st.done && !_goalsSeen.Contains(st.text)) GoalDone(st.text);
                _goalsDone = doneCount;
                foreach (var st in c.steps) if (st.done) _goalsSeen.Add(st.text);
                _objSteps.Clear();
                // once the hard part is done, the long wait (years of practice) can be skipped
                Show(_skipBtn, challenge && c.state == ChallengeState.InProgress && doneCount >= 3 && S.Mode == SessionMode.Playing);
                int shownOpen = 0, lastDone = -1;
                for (int i = 0; i < c.steps.Count; i++) if (c.steps[i].done) lastDone = i;
                for (int i = 0; i < c.steps.Count; i++)
                {
                    var (text, done) = c.steps[i];
                    // sandbox: the latest finished goal and the next two open ones, never a wall of text
                    if (!challenge && done && i != lastDone) continue;
                    if (!challenge && !done && ++shownOpen > 2) continue;
                    var ic = new UIIcon(done ? "check" : "dotEmpty", 14) { Tint = done ? new Color(0.6f, 0.95f, 0.55f) : new Color(1, 1, 1, 0.5f) };
                    _objSteps.Add(Row(ic, L(" " + text, done ? "small" : "tiny")));
                    // the very next goal says how to do it
                    if (!challenge && !done && shownOpen == 1 && i < c.hints.Count && !string.IsNullOrEmpty(c.hints[i]))
                        _objSteps.Add(L("How: " + c.hints[i], "goal-hint"));
                }
            }
        }

        readonly Dictionary<PowerType, Label> _powerNames = new Dictionary<PowerType, Label>();

        /// <summary>
        /// Which powers this world has buttons for. In a free village pushing is what the player's own hand is for, and the
        /// others are called what one holds: the wind, a light, the crow.
        /// </summary>
        void OfferPowers()
        {
            PC.Offered = PowerController.For(S.World, S.Round != null);
            bool hands = !PC.Offered.Contains(PowerType.Nudge);
            foreach (var (p, _, name) in PowerDefs)
            {
                Show(_powerButtons[p], PC.Offered.Contains(p));
                _powerNames[p].text = !hands ? name : p == PowerType.Gust ? "Wind" : p == PowerType.Distract ? "Light" : p == PowerType.Drop ? "Crow" : name;
                _powerButtons[p].tooltip = hands ? PowerController.FingerHint(p) : PowerController.HintFor(p);
            }
        }

        void RefreshPowers()
        {
            foreach (var kv in _powerButtons) kv.Value.EnableInClassList("power-on", PC.Active == kv.Key);
            _hud.EnableInClassList("power-armed", PC.Active.HasValue);
        }

        // ------------------------------------------------------------------ inspector

        void CloseInspector()
        {
            Show(_inspector, false);
            _inspecting = default;
            _inspectEvent = null;
            if (S?.View != null) S.View.Selected = default;
            Rig.Follow = null;
            ClearTrail();
        }

        void Inspect(PickResult pick)
        {
            if (_lesson == Lesson.Watching || _lessonCard != null && _lesson != Lesson.Last) return; // one thing at a time
            if (S.Round != null) return;    // a tap that misses in the heat of a round must not open a page
            if (pick.kind == PickKind.None || pick.kind == PickKind.Ground) { CloseInspector(); return; }
            if (_lesson == Lesson.Last) LeaveLesson();   // they would rather look at somebody than read on
            _inspecting = pick;
            _inspectEvent = null;
            S.View.Selected = pick;
            Audio?.Ui("select");
            Show(_inspector, true);
            ClearTrail();
            if (pick.kind == PickKind.Citizen)
            {
                KeepInView(pick.id);
                if (Rig.Distance > 60) Rig.Distance = 40;
            }
            RefreshInspector();
        }

        Label _inspectorTitle;

        /// <summary>The name of the page belongs beside the button that closes it.</summary>
        void LiftTitle()
        {
            var l = _inspectorBody.childCount > 0 ? _inspectorBody[0] as Label : null;
            if (l == null || !l.ClassListContains("h1")) { _inspectorTitle.text = ""; return; }
            _inspectorTitle.text = l.text;
            l.RemoveFromHierarchy();
        }

        /// <summary>The camera goes where they go; on a phone it keeps them above the page that tells about them.</summary>
        void KeepInView(int id) =>
            Rig.Follow = () => Rig.Above(S.View.PositionOf(PickKind.Citizen, id, S.DisplayTime), Rig.Distance, Rig.Yaw, Rig.Pitch, _root.ClassListContains("portrait") ? 0.2f : 0);

        World _tallyWorld;
        int _tallyOf = -1, _tallyAt, _tallyFalls, _tallyLaughs;

        /// <summary>How often somebody has been knocked over, and laughed at.</summary>
        void Tally(World w, int id)
        {
            var all = w.Ledger.Events;
            if (_tallyWorld != w || _tallyOf != id || _tallyAt > all.Count) { _tallyWorld = w; _tallyOf = id; _tallyAt = _tallyFalls = _tallyLaughs = 0; }
            for (; _tallyAt < all.Count; _tallyAt++)
            {
                var e = all[_tallyAt];
                if (e.actors.Length == 0) continue;
                if (ScoreKeeper.IsFall(e) && e.actors[0] == id) _tallyFalls++;
                else if (e.type == SimEventType.Laughter && e.actors[e.actors.Length - 1] == id) _tallyLaughs++;
            }
        }

        static string Times(int n) => n == 1 ? "once" : n == 2 ? "twice" : n + " times";

        void RefreshInspector()
        {
            if (_inspectEvent != null) return; // event pages are static
            var w = S.World;
            _inspectorBody.Clear();
            switch (_inspecting.kind)
            {
                case PickKind.Citizen: CitizenPage(w, w.GetCitizen(_inspecting.id)); break;
                case PickKind.Building: BuildingPage(w, w.GetBuilding(_inspecting.id)); break;
                case PickKind.Prop: PropPage(w, w.GetProp(_inspecting.id)); break;
            }
            LiftTitle();
        }

        static string TraitList(Trait t, bool grownUp)
        {
            var l = new List<string>();
            // (whoever will be a romantic one day is simply a dreamer until then)
            foreach (Trait x in Enum.GetValues(typeof(Trait))) if (x != Trait.None && (t & x) != 0) l.Add(x == Trait.Romantic && !grownUp ? "Dreamy" : x.ToString());
            return l.Count == 0 ? "Ordinary" : string.Join(", ", l);
        }

        static string Doing(World w, Citizen c)
        {
            var a = c.activity;
            if (a == null) return "-";
            if (w.IsDown(c)) return "Flat on the ground";
            string node = a.nodeId >= 0 ? w.Nav.Node(a.nodeId).name : "", place = PlaceName(node);
            string at = (place == "the lanes" || place == "the pasture" || place == "the orchard" || place.EndsWith("field") ? "in " : "at ") + place;
            return a.kind switch
            {
                ActivityKind.Travel => place == "home" ? "Walking home" : "Walking to " + place,
                ActivityKind.Sleep => "Asleep",
                ActivityKind.Work => "Working " + at,
                ActivityKind.Play => "Playing on the green",
                ActivityKind.Distracted => "Lost in wonder at a glimmer",
                ActivityKind.FightFire => "Fighting a fire!",
                ActivityKind.Flee => "Running away!",
                ActivityKind.OffMap => "Away beyond the pass",
                ActivityKind.Trade => "Trading at the market",
                ActivityKind.Socialize => "Chatting " + at,
                ActivityKind.Study => "Learning " + at,
                ActivityKind.Build => "Building",
                ActivityKind.Pray => "Praying at the chapel",
                ActivityKind.Recover => "Recovering at home",
                ActivityKind.Fetch => "Carrying water from the river",
                ActivityKind.Festival => "At the festival",
                ActivityKind.Eat => "Eating" + (node == "Tavern" ? " at the tavern" : ""),
                _ => "Standing about " + at
            };
        }

        /// <summary>What people call it: the names in the layout are for the code.</summary>
        static string PlaceName(string node) => node.StartsWith("Door_") ? "home" : node.StartsWith("J_") ? "the lanes" : node switch
        {
            "Well" => "the well", "Market" => "the market", "Green" => "the green", "Tavern" => "the tavern", "Chapel" => "the chapel", "Forge" => "the forge", "Granary" => "the granary",
            "Barn" => "the barn", "Workshop" => "the workshop", "ElderHall" => "the Moot Hall", "FieldW" => "the west field", "FieldE" => "the east field", "FieldS" => "the south field",
            "Pasture" => "the pasture", "Riverbank" => "the river", "ForestCamp" => "the forest camp", "MillSite" => "the water mill", "Orchard" => "the orchard",
            "BridgeW" => "the bridge", "BridgeE" => "the bridge", "EastGate" => "the east road", "Hill" => "the hill", "ClockSite" => "the clock tower", "Library" => "the library",
            _ => "the village",
        };

        void Bar(VisualElement parent, string label, float v, Color c)
        {
            parent.Add(L($"{label}  {(int)(v * 100)}", "tiny"));
            var b = new VisualElement(); b.AddToClassList("bar");
            var f = new VisualElement(); f.AddToClassList("bar-fill"); f.style.width = new Length(Mathf.Clamp01(v) * 100, LengthUnit.Percent); f.style.backgroundColor = c;
            b.Add(f);
            parent.Add(b);
        }

        void CitizenPage(World w, Citizen c)
        {
            if (c == null) return;
            var b = _inspectorBody;
            b.Add(L(c.Name, "h1"));
            int age = c.AgeYears(w.Time);
            b.Add(L($"{World.OccupationName(c.occupation)} · {age} years{(c.alive ? "" : " · died")}{(c.id == w.ElderId ? " · ELDER" : "")}", "gold"));
            // who they love: what Beckon needs for a romance
            var spouse = c.spouseId >= 0 ? w.GetCitizen(c.spouseId) : null;
            Citizen sweetheart = null;
            foreach (var r in c.relations.Values) if (r.kind == RelationKind.Courting) { sweetheart = w.GetCitizen(r.otherId); break; }
            string heart = spouse != null ? $"Married to {spouse.Name}" : sweetheart != null ? $"Courting {sweetheart.Name}" : age >= World.GrownUp ? "Single" : "";
            b.Add(L(Doing(w, c) + (heart != "" ? "  ·  " + heart : ""), "small"));
            Tally(w, c.id);
            b.Add(L(_tallyFalls == 0 ? "Has never been knocked over. So far." : "Knocked over " + Times(_tallyFalls) + (_tallyLaughs > 0 ? ", laughed at " + Times(_tallyLaughs) + "." : "."), "small"));
            if (c.offMapResident && c.cargo != "") b.Add(L($"Carrying today: {c.cargo}", "small"));
            if (!string.IsNullOrEmpty(c.goal)) b.Add(L($"Dreams of: {char.ToLowerInvariant(c.goal[0])}{c.goal.Substring(1)}", "small"));
            var tags = new VisualElement(); tags.AddToClassList("row"); tags.AddToClassList("wrap");
            foreach (var part in TraitList(c.traits, age >= World.GrownUp).Split(',')) tags.Add(L(part.Trim(), "tag"));
            foreach (var m in c.marks.Keys) if (m.StartsWith("spark:")) tags.Add(L("Spark: " + m.Substring(6), "tag"));
            b.Add(tags);
            b.Add(L("NEEDS & SKILLS", "h2"));
            Bar(b, "Mood", c.mood, new Color(0.95f, 0.78f, 0.4f));
            Bar(b, "Craft", c.craft / 100f, new Color(0.55f, 0.75f, 0.95f));
            Bar(b, "Lore", c.lore / 100f, new Color(0.75f, 0.6f, 0.95f));
            b.Add(L($"Wealth {c.wealth} coins · Renown {c.fame}", "tiny"));
            b.Add(L("PEOPLE", "h2"));
            foreach (var r in c.relations.Values.OrderByDescending(r => Math.Abs(r.affinity)).Take(6))
            {
                var o = w.GetCitizen(r.otherId);
                if (o == null) continue;
                var row = Row(L($"{o.Name}", "small"), Spacer(), L(r.kind.ToString(), "tiny", "whole"));
                row.AddToClassList("chron-row");
                int oid = o.id;
                row.RegisterCallback<ClickEvent>(_ => Inspect(new PickResult { kind = PickKind.Citizen, id = oid }));
                b.Add(row);
            }
            b.Add(L("MEMORIES", "h2"));
            foreach (var m in Enumerable.Reverse(c.memories).Take(8))
            {
                var row = Row(L(SimTime.FormatShort(m.time), "tiny"), L("  " + m.text, "small"));
                row.AddToClassList("chron-row");
                var ev = w.Ledger.Get(m.eventId);
                if (ev != null) row.RegisterCallback<ClickEvent>(_ => ShowEvent(ev));
                b.Add(row);
            }
            if (c.memories.Count == 0) b.Add(L("Nothing remarkable has happened to them. Yet.", "tiny"));
            b.Add(Btn("Follow with the camera", () => { KeepInView(c.id); Rig.Distance = 22; }, "btn-ghost"));
        }

        void BuildingPage(World w, Building bl)
        {
            if (bl == null) return;
            var b = _inspectorBody;
            b.Add(L(bl.name, "h1"));
            string[] tiers = { "Thatch, wattle and good intentions.", "Timber frame. It creaks at night.", "Dressed stone. Somebody is doing well.", "Brick, and very proud of it.", "Brick, soot and a slate roof." };
            string state = bl.destroyed ? "In ruins. People still walk round it." : bl.buildProgress < 1 ? $"Being built: {(int)(bl.buildProgress * 100)}% done." : bl.type switch
            {
                BuildingType.House => tiers[Mathf.Clamp(bl.tier, 0, 4)],
                BuildingType.Well => "Everybody comes past here at least once a day.",
                BuildingType.Market => "Full before noon. A good place for accidents.",
                BuildingType.Tavern => "Warm and loud after dark. The barrels are kept outside.",
                BuildingType.Chapel => "Weddings, funerals, and a bell that carries to the last field.",
                BuildingType.Forge => "Hot iron and loose sparks. A gust here can travel.",
                BuildingType.Granary => "Everything there is to eat until the next harvest.",
                BuildingType.Barn => "Hay, animals, and a door that never quite shuts.",
                BuildingType.Workshop => "Where the tinkerer keeps the half-finished ideas.",
                BuildingType.ElderHall => "Where the Elder listens and everybody else argues.",
                BuildingType.Haystack => "Soft to land on. Burns very well.",
                BuildingType.Mill => "Turns grain into flour, and flour into clouds.",
                BuildingType.Windmill => "Grinds the grain whenever the wind agrees.",
                BuildingType.ClockTower => "Now everybody knows exactly how late they are.",
                BuildingType.Library => "Books, and people who say hush.",
                BuildingType.Wall => "Built after the last thing that went wrong.",
                _ => "",
            };
            if (state != "") b.Add(L(state, "small"));
            var fire = w.FireAt(bl.id);
            if (fire != null) b.Add(L($"ON FIRE · intensity {(int)(fire.intensity * 100)}% · {fire.firefighters} with buckets", "gold"));
            if (bl.flammable && !(bl.type == BuildingType.House && bl.tier >= 2)) b.Add(L("Catches fire easily.", "tiny"));
            if (bl.type == BuildingType.House)
            {
                b.Add(L("RESIDENTS", "h2"));
                foreach (var c in w.Citizens.Where(c => c.IsActive && c.homeBuildingId == bl.id))
                {
                    var row = Row(L(c.Name, "small"), Spacer(), L(World.OccupationName(c.occupation), "tiny", "whole"));
                    row.AddToClassList("chron-row");
                    int id = c.id;
                    row.RegisterCallback<ClickEvent>(_ => Inspect(new PickResult { kind = PickKind.Citizen, id = id }));
                    b.Add(row);
                }
            }
            if (bl.causeEventId >= 0)
            {
                var ev = w.Ledger.Get(bl.causeEventId);
                if (ev != null) { b.Add(L("WHY IT EXISTS", "h2")); b.Add(Btn(ev.title, () => ShowEvent(ev), "btn-ghost")); }
            }
            if (bl.type == BuildingType.Granary) b.Add(L($"Stores: {w.Food:0} portions ({w.DaysOfFood:0} days)", "small"));
        }

        void PropPage(World w, Prop p)
        {
            if (p == null) return;
            var b = _inspectorBody;
            b.Add(L(p.label.Length > 0 ? char.ToUpper(p.label[0]) + p.label.Substring(1) : p.type.ToString(), "h1"));
            string hint = p.type switch
            {
                PropType.Pebble => "A small stone by the road. Push it, and see how far it goes. Or who it meets.",
                PropType.Lantern => p.state == 0 ? "Lit from dusk until after midnight. Whoever takes it off its hook had better not drop it." : "It has fallen.",
                PropType.Cart => p.state == 0 ? "Parked on the slope above the chapel lane, held by one wooden chock." : "It has already rolled.",
                PropType.Beehive => "Very full, and very cross. A push sends the bees after whoever is near.",
                PropType.Barrels => "Stacked by an optimist. A push sends them rolling down the lane.",
                PropType.GoatGate => "The only thing between four goats and the village. They go after people.",
                PropType.ChapelBell => "One pull on the rope and everybody comes to see what is wrong.",
                PropType.Laundry => "Clean sheets, loosely pegged. In a breeze they look a lot like ghosts.",
                PropType.MelonStall => "Round things on a slope. What could happen?",
                PropType.ShopSign => p.state == 1 ? "One nail left. It is waiting for somebody to walk underneath." : p.state == 2 ? "Down at last." : "Two nails, right at head height. Push one out, and the next to walk underneath will know about it.",
                PropType.GroundItem => "Dropped and waiting to be found. Who finds it - and what they are like - decides what happens next.",
                _ => ""
            };
            b.Add(L(hint, "small"));
            if (p.causeEventId >= 0)
            {
                var ev = w.Ledger.Get(p.causeEventId);
                if (ev != null) { b.Add(L("HOW IT GOT HERE", "h2")); b.Add(Btn(ev.title, () => ShowEvent(ev), "btn-ghost")); }
            }
            if (World.IsToy(p.type) && p.state != 0 && !(S.Hand.On && S.World.CanLift(p))) b.Add(L("It has just gone off. Somebody will put it right soon.", "small"));
            else if (S.Hand.On) b.Add(L(Hand.HintFor(p), "small", "gold"));
            else if (World.IsToy(p.type)) b.Add(Btn("Push it", () => PC.Push(p), "btn-primary"));
            else if (p.nudgeable) b.Add(Btn("Nudge it", () => { PC.Select(PowerType.Nudge); RefreshPowers(); }, "btn-primary"));
        }

        /// <summary>The causal chain of an event, as an inspector page plus a glowing trail in the world.</summary>
        void ShowEvent(SimEvent e)
        {
            if (e == null) return;
            var w = S.World;
            _inspectEvent = e;
            _inspecting = default;
            S.View.Selected = default;
            Show(_inspector, true);
            var b = _inspectorBody;
            b.Clear();
            b.Add(L(e.title, "h1"));
            b.Add(L(Fmt(e.time), "gold"));
            b.Add(L(e.detail, "small"));
            if (e.roots.Length > 0) b.Add(L($"Traces back to {e.roots.Length} of your intervention{(e.roots.Length == 1 ? "" : "s")} · {e.depth} links deep", "tag"));
            else if (!e.IsIntervention) b.Add(L("This happened without your touch.", "tiny"));

            var chain = w.Ledger.PrimaryChain(e.id);
            if (chain.Count > 1) b.Add(L("HOW IT CAME TO PASS", "h2"));
            if (chain.Count > 1) foreach (var c in chain)
            {
                var node = new VisualElement(); node.AddToClassList("chain-node");
                if (c.IsIntervention) node.AddToClassList("chain-root");
                node.Add(L(c.title, c.id == e.id ? "gold" : "small"));
                node.Add(L(When(c.time, e.time), "tiny"));
                var cc = c;
                node.RegisterCallback<ClickEvent>(_ => { if (cc.id != e.id) ShowEvent(cc); });
                b.Add(node);
            }
            var desc = CameOf(w, e, 6, out int all);
            if (desc.Count > 0)
            {
                b.Add(L("WHAT CAME OF IT", "h2"));
                foreach (var d in desc)
                {
                    var dd = d;
                    var row = Row(L(d.title, "small"), Spacer(), L(When(d.time, e.time), "tiny", "whole"));
                    row.AddToClassList("chron-row");
                    row.RegisterCallback<ClickEvent>(_ => ShowEvent(dd));
                    b.Add(row);
                }
                if (all > desc.Count) b.Add(L(all - desc.Count == 1 ? "and one thing more" : "and " + N(all - desc.Count) + " things more", "tiny"));
            }
            int fullAncestry = w.Ledger.Ancestry(e.id).Count;
            var actions = new VisualElement(); actions.AddToClassList("row"); actions.AddToClassList("wrap");
            if (e.hasPos) actions.Add(Btn("Show me", () => Rig.FocusOn(TerrainBuilder.Ground(e.pos), 28, 1.4f), "btn-ghost"));
            if (S.Mode == SessionMode.Playing) actions.Add(Btn("Replay", () => Veil("Rewinding time", S.ReplaySteps(e)), "btn-ghost"));
            if (S.Mode == SessionMode.Playing) actions.Add(Btn("What if...", () => Veil("Splitting the timeline", S.BranchSteps(Math.Max(World.StartTime, e.time - SimTime.Hour))), "btn-ghost"));
            if (fullAncestry > chain.Count - 1 || e.roots.Length > 0)
            {
                Button more = null;     // (there is only one insight into an event: once it is on the card, the offer is over)
                more = Offer(actions, Placements.HistoricalInsight, "Historical Insight (ad)", () => Rewarded(Placements.HistoricalInsight, () => { more.RemoveFromHierarchy(); Insight(e); }));
            }
            b.Add(actions);
            LiftTitle();
            ShowTrail(chain);
            S.Timeline?.AddBookmark(e);
        }

        /// <summary>Rewarded: the complete web of causes, and an honest counterfactual check.</summary>
        void Insight(SimEvent e)
        {
            var w = S.World;
            var b = _inspectorBody;
            b.Add(L("HISTORICAL INSIGHT", "h2"));
            var anc = w.Ledger.Ancestry(e.id);
            b.Add(L($"{anc.Count} earlier events fed into this one:", "small"));
            foreach (var a in anc.Take(16)) b.Add(L($"· {SimTime.FormatShort(a.time)}  {a.title}", "tiny"));
            if (e.roots.Length > 0 && S.Timeline != null)
            {
                Veil("Imagining a world without that", WithoutSteps(e, w, b), canStop: false); // they watched an ad for this: see it through
            }
        }

        /// <summary>Live the same history without the act that started it, and see whether this still happens.</summary>
        IEnumerable<Progress> WithoutSteps(SimEvent e, World w, VisualElement into)
        {
            var root = w.Ledger.Get(e.roots[0]);
            var without = new List<PlayerInput>();
            foreach (var i in S.Timeline.Inputs) if (i.time != root.time || i.kind != InputKind.Power) without.Add(i);
            var again = S.Timeline.Again(without, Math.Min(w.Time, e.time + SimTime.Day));
            while (!again.Done) { again.Step(); yield return again.Progress; }
            bool stillHappens = again.World.Ledger.Events.Any(x => x.type == e.type && x.title == e.title);
            into.Add(L(stillHappens
                ? $"Tested against a world where you never did '{root.title}': this would have happened anyway."
                : $"Tested against a world where you never did '{root.title}': this never happens. It is truly your doing.", "gold"));
        }

        // ------------------------------------------------------------------ rewarded ads

        /// <summary>
        /// Is there an ad to offer here? A button that only answers "not right now" is not shown. Before "Your choice" has been
        /// answered nothing is loaded yet: then the offer stands, and the question comes first.
        /// </summary>
        bool CanOffer(string placement) => !GameSettings.ConsentAsked || Svc.Ads.CanShow(placement, out _);

        readonly List<(Button button, string placement)> _offers = new List<(Button, string)>();
        float _offerTick;

        /// <summary>
        /// The one way to put a button for an ad on a page. It is made only if there is an offer, and it is there only as long as
        /// the offer stands: when the answer becomes "not right now" while the page is open, the button leaves its place empty,
        /// so that nothing moves under anybody's finger, and it is back as soon as the answer is yes again.
        /// </summary>
        Button Offer(VisualElement into, string placement, string text, Action go, params string[] classes)
        {
            if (!CanOffer(placement)) return null;
            var b = Btn(text, go, classes);
            b.AddToClassList("btn-ad");
            into.Add(b);
            _offers.Add((b, placement));
            return b;
        }

        void TickOffers(bool now = false)
        {
            if (_offers.Count == 0 || !now && Time.unscaledTime < _offerTick) return;
            _offerTick = Time.unscaledTime + 0.5f;
            _offers.RemoveAll(o => o.button.panel == null);
            foreach (var (b, placement) in _offers) b.style.visibility = CanOffer(placement) ? Visibility.Visible : Visibility.Hidden;
        }

        void Rewarded(string placement, Action grant)
        {
            if (S.Timeline == null && placement != Placements.BonusWorld) return;
            if (!GameSettings.ConsentAsked) { ShowConsent(() => Rewarded(placement, grant)); return; }
            Svc.Ads.ShowRewarded(placement, g => grant(), (res, why) =>
            {
                if (res == AdResult.Unavailable) Toast("No ad is available right now - try again later. (" + why + ")");
                else if (res == AdResult.Blocked) Toast("Not available right now: " + why);
                else if (res == AdResult.Skipped) Toast("Closed early, so there is no reward. You can try again whenever you like.");
                else if (res == AdResult.Failed) Toast("The ad would not play. Try again in a moment.");
                TickOffers(true);
            });
        }
    }
}
