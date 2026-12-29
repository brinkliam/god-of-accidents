using System;
using System.Collections.Generic;
using GOA.Sim;
using UnityEngine;
using UnityEngine.UIElements;

namespace GOA.Game
{
    /// <summary>
    /// The web of history: every notable event as a glowing node in time, every cause as a luminous thread.
    /// Threads descending from a player intervention take that intervention's colour. Selecting a node lights up
    /// everything that led to it and everything it led to. Scroll or pinch to zoom, drag to pan.
    /// </summary>
    public sealed class TimelineGraph : VisualElement
    {
        World _w;
        readonly List<SimEvent> _shown = new List<SimEvent>();
        readonly Dictionary<int, Vector2> _pos = new Dictionary<int, Vector2>();
        readonly HashSet<int> _ancestry = new HashSet<int>();
        readonly HashSet<int> _descend = new HashSet<int>();
        readonly Dictionary<int, int> _rootHue = new Dictionary<int, int>();
        public int Selected = -1;
        public event Action<SimEvent> OnSelect;
        float _zoom = 1, _panX;
        Vector2 _dragStart; float _panStart; bool _dragging; bool _moved;
        readonly Dictionary<int, Vector2> _fingers = new Dictionary<int, Vector2>();
        float _pinch;
        readonly List<float> _ticks = new List<float>();
        readonly List<SimEvent> _byWeight = new List<SimEvent>();          // the same as _shown, what matters most first
        readonly HashSet<int> _chain = new HashSet<int>();                 // straight back from the selected event to where it began
        readonly Dictionary<int, int> _rowOf = new Dictionary<int, int>();
        float[] _all = new float[0], _yours = new float[0];                // how much went on, lane by lane and column by column, and how much of it was the player's doing
        int _columns;
        readonly VisualElement _labels;
        long _t0, _t1;

        static readonly SimEventType[] Lanes =
        {
            SimEventType.Intervention,
        };

        static int LaneOf(SimEvent e)
        {
            if (e.turningPoint && !e.IsIntervention) return 6;     // whatever it was about
            switch (e.type)
            {
                case SimEventType.Intervention: return 0;
                case SimEventType.Trip: case SimEventType.ItemDropped: case SimEventType.ItemFound: case SimEventType.CartRoll: case SimEventType.LanternFall: case SimEventType.Injury:
                case SimEventType.WellBroken: case SimEventType.LightningStrike: case SimEventType.Mishap: case SimEventType.Startled: case SimEventType.Tumble: case SimEventType.Prank:
                case SimEventType.Panic: case SimEventType.Strike: case SimEventType.Miracle: return 1;
                case SimEventType.Meeting: case SimEventType.Courtship: case SimEventType.Marriage: case SimEventType.Birth: case SimEventType.Rivalry: case SimEventType.Death:
                case SimEventType.Emigration: case SimEventType.Friendship: case SimEventType.Laughter: case SimEventType.Quarrel: case SimEventType.Brawl: case SimEventType.Feud:
                case SimEventType.Theft: case SimEventType.Sabotage: case SimEventType.Gamble: return 2;
                case SimEventType.Spark: case SimEventType.Apprenticeship: case SimEventType.ComingOfAge: case SimEventType.Discovery: case SimEventType.Heroism: case SimEventType.Rescue:
                case SimEventType.Donation: case SimEventType.Invention: return 3;
                case SimEventType.FireStarted: case SimEventType.FireSpread: case SimEventType.FireExtinguished: case SimEventType.BuildingDestroyed: case SimEventType.FoodLoss:
                case SimEventType.Famine: case SimEventType.Storm: return 4;
                case SimEventType.Scarcity: case SimEventType.MerchantFortune: case SimEventType.Prosperity: case SimEventType.Construction: case SimEventType.PopulationMilestone:
                case SimEventType.ItemSold: case SimEventType.Arrival: case SimEventType.TownEvent: case SimEventType.Celebration: return 5;
                default: return 6;
            }
        }

        public static readonly string[] LaneNames = { "Your hand", "Accidents", "Lives & loves", "Minds & deeds", "Fire & loss", "Fortune", "Turning points" };

        public TimelineGraph()
        {
            style.flexGrow = 1;
            generateVisualContent += Draw;
            _labels = new VisualElement { pickingMode = PickingMode.Ignore };
            _labels.style.position = Position.Absolute;
            _labels.style.left = 0; _labels.style.top = 0; _labels.style.right = 0; _labels.style.bottom = 0;
            Add(_labels);
            RegisterCallback<WheelEvent>(OnWheel);
            RegisterCallback<PointerDownEvent>(OnDown);
            RegisterCallback<PointerMoveEvent>(OnMove);
            RegisterCallback<PointerUpEvent>(OnUp);
            RegisterCallback<PointerCancelEvent>(e => Lift(e.pointerId));
            RegisterCallback<GeometryChangedEvent>(_ => Layout());
        }

        public void SetWorld(World w)
        {
            _w = w;
            _shown.Clear(); _rootHue.Clear();
            int hue = 0;
            // falls and laughs only appear where they led to something, or the web would show nothing else
            var led = new HashSet<int>();
            var all = w.Ledger.Events;
            for (int i = all.Count - 1; i >= 0; i--)
            {
                var e = all[i];
                bool show = e.IsIntervention || (UIRoot.Slapstick(e) ? led.Contains(e.id) : e.magnitude >= 2 || (e.roots.Length > 0 && e.magnitude >= 1));
                if (!show) continue;
                _shown.Add(e);
                foreach (var c in e.causes) led.Add(c);
            }
            _shown.Reverse();
            foreach (var e in _shown) if (e.IsIntervention) _rootHue[e.id] = hue++ % Palette.RootHues.Length;
            _byWeight.Clear(); _byWeight.AddRange(_shown); _rowOf.Clear();
            _byWeight.Sort((a, b) => Weight(a) != Weight(b) ? Weight(b).CompareTo(Weight(a)) : b.id.CompareTo(a.id));
            // only the time that has been lived: a village three days old would otherwise be squeezed against the edge
            _t0 = World.StartTime;
            _t1 = Math.Max(w.Time, _t0 + 6 * SimTime.Hour);
            Layout();
        }

        /// <summary>Marks along the top: hours on a first day, then days, seasons and years, as close together as they can be read.</summary>
        void Ticks(float width)
        {
            _ticks.Clear();
            const long H = SimTime.Hour, D = SimTime.Day, Y = SimTime.Year;
            long[] steps = { H, 3 * H, 6 * H, 12 * H, D, 7 * D, Y, 2 * Y, 5 * Y, 10 * Y, 20 * Y, 50 * Y, 100 * Y };
            double per = (width - 80) * _zoom / Math.Max(1.0, _t1 - _t0);
            long step = steps[steps.Length - 1];
            // how much room a mark needs: a time, a day (only its number, where it is narrow), a season, a year
            foreach (var s in steps) if (s * per >= (s < D ? 54 : s == D ? 28 : s < Y ? 64 : 48) * Larger) { step = s; break; }
            float free = 0;   // where the last mark's words end
            for (long t = (_t0 / step) * step; t <= _t1; t += step)
            {
                float x = XOf(t, width);
                if (t < _t0 || x < 20 || x > width - 14) continue;
                string text = step >= Y ? "Year " + (t / Y + 1) : step == 7 * D ? (t % Y == 0 ? "Year " + (t / Y + 1) : SimTime.SeasonOf(t).ToString())
                    : t % D != 0 ? $"{t % D / H}:00" : step == D && step * per < 74 * Larger && free > 0 && SimTime.DayOfSeason(t) > 1 ? SimTime.DayOfSeason(t).ToString() : SimTime.SeasonOf(t) + " " + SimTime.DayOfSeason(t);
                _ticks.Add(x);
                if (x + 3 < free) continue;
                free = x + 3 + text.Length * 6.7f * Larger + 5;
                var l = new Label(text) { pickingMode = PickingMode.Ignore };
                l.AddToClassList("tiny");
                l.style.position = Position.Absolute; l.style.left = x + 3; l.style.top = 4;
                _labels.Add(l);
            }
        }

        public void Select(int id)
        {
            Selected = id;
            _ancestry.Clear(); _descend.Clear(); _chain.Clear();
            if (_w != null && id >= 0)
            {
                foreach (var c in _w.Ledger.PrimaryChain(id)) _chain.Add(c.id);
                foreach (var a in _w.Ledger.Ancestry(id)) _ancestry.Add(a.id);
                foreach (var d in _w.Ledger.Descendants(id)) _descend.Add(d.id);
            }
            Layout();
        }

        float XOf(long t, float width)
        {
            double u = (double)(t - _t0) / Math.Max(1, _t1 - _t0);
            return (float)(40 + u * (width - 80) * _zoom + _panX);
        }

        static int Weight(SimEvent e) => (e.IsIntervention ? 1000 : 0) + (e.turningPoint ? 100 : 0) + (e.roots.Length > 0 ? 25 : 0) + e.magnitude * 10;
        static bool Matters(SimEvent e) => e.IsIntervention || e.turningPoint || e.roots.Length > 0 && e.magnitude >= 2;

        const float Cell = 13f, Edge = 52f, Step = 6f;

        /// <summary>
        /// Everything looks for a place in its lane. A long history has far more events than room, so what matters most chooses
        /// first, and what finds no room goes without a dot of its own: it only swells the band behind the dots, until the player
        /// zooms in.
        /// </summary>
        void Place(float width, float laneH)
        {
            int rows = Mathf.Clamp((int)(laneH / 11f), 2, 5), cells = Mathf.CeilToInt((width + 2 * Edge) / Cell) + 2;
            float apart = Mathf.Min(11f, laneH * 0.8f / rows);
            var spots = new float[LaneNames.Length * rows * cells];     // where the dot in that cell is, or 0
            bool roomy = _shown.Count < 160;

            bool Clear(int lane, int row, float at, float room)
            {
                int c = (int)(at / Cell), reach = room > Cell ? 2 : 1, first = (lane * rows + row) * cells;
                for (int i = Mathf.Max(0, c - reach); i <= Mathf.Min(cells - 1, c + reach); i++)
                    if (spots[first + i] > 0 && Mathf.Abs(spots[first + i] - at) < room) return false;
                return true;
            }

            void Put(SimEvent e, bool must)
            {
                if (_pos.ContainsKey(e.id)) return;
                int lane = LaneOf(e);
                float x = XOf(e.time, width), at = x + Edge, middle = 30 + (lane + 0.5f) * laneH;
                if (at <= 0 || at >= width + 2 * Edge) { if (must || Matters(e)) _pos[e.id] = new Vector2(x, middle); return; }  // out of sight, but a thread of its may not be
                if (!must && !roomy && !Matters(e)) for (int r = 0; r < rows; r++) if (!Clear(lane, r, at, 22)) return;
                // from the middle outwards, or where it was before if that is still free: dots that jump about can't be tapped
                int found = _rowOf.TryGetValue(e.id, out int before) && before < rows && Clear(lane, before, at, Cell) ? before : -1;
                for (int k = 0; k < rows && found < 0; k++)
                {
                    int r = rows / 2 + (k % 2 == 0 ? k / 2 : -(k + 1) / 2);
                    if (r >= 0 && r < rows && Clear(lane, r, at, Cell)) found = r;
                }
                if (found < 0) { if (!must && !e.IsIntervention) return; found = rows / 2; }
                _rowOf[e.id] = found;
                spots[(lane * rows + found) * cells + (int)(at / Cell)] = at;
                _pos[e.id] = new Vector2(x, middle + (found - (rows - 1) * 0.5f) * apart);
            }

            if (Selected >= 0)
            {
                foreach (var e in _byWeight) if (_chain.Contains(e.id)) Put(e, true);
                foreach (var e in _byWeight) if (_ancestry.Contains(e.id) || _descend.Contains(e.id)) Put(e, false);
            }
            foreach (var e in _byWeight) Put(e, false);
        }

        /// <summary>How much went on at every moment: the bands behind the dots.</summary>
        void Count(float width)
        {
            _columns = Mathf.CeilToInt(width / Step) + 1;
            _all = new float[LaneNames.Length * _columns]; _yours = new float[LaneNames.Length * _columns];
            foreach (var e in _shown)
            {
                int c = Mathf.RoundToInt(XOf(e.time, width) / Step);
                if (c < 0 || c >= _columns || e.IsIntervention) continue;
                int i = LaneOf(e) * _columns + c;
                _all[i] += 1 + e.magnitude;
                if (e.roots.Length > 0) _yours[i] += 1 + e.magnitude;
            }
            Soften(_all); Soften(_yours);
        }

        void Soften(float[] much)
        {
            for (int pass = 0; pass < 3; pass++)
                for (int lane = 0; lane < LaneNames.Length; lane++)
                {
                    int first = lane * _columns;
                    float left = much[first];
                    for (int c = 0; c < _columns; c++)
                    {
                        float here = much[first + c], right = c + 1 < _columns ? much[first + c + 1] : here;
                        much[first + c] = (left + 2 * here + right) * 0.25f;
                        left = here;
                    }
                }
        }

        void Band(Painter2D p, float[] much, int lane, float laneH, Color colour)
        {
            float middle = 30 + (lane + 0.5f) * laneH;
            float Half(int i) { float m = much[lane * _columns + i]; return m < 0.05f ? 0 : Mathf.Min(laneH * 0.42f, 2.4f * Mathf.Log(1 + m * 3)); }
            p.fillColor = colour;
            for (int c = 0; c < _columns; c++)
            {
                if (Half(c) <= 0) continue;
                int from = c;
                while (c < _columns && Half(c) > 0) c++;
                p.BeginPath();
                p.MoveTo(new Vector2((from - 1) * Step, middle));
                for (int i = from; i < c; i++) p.LineTo(new Vector2(i * Step, middle - Half(i)));
                p.LineTo(new Vector2(c * Step, middle));
                for (int i = c - 1; i >= from; i--) p.LineTo(new Vector2(i * Step, middle + Half(i)));
                p.ClosePath();
                p.Fill();
            }
        }

        void Layout()
        {
            _pos.Clear();
            var r = contentRect;
            if (_w == null || !(r.width >= 10 && r.height >= 60)) { MarkDirtyRepaint(); return; }   // no size yet is "not a number"
            float laneH = (r.height - 40) / LaneNames.Length;
            Place(r.width, laneH);
            Count(r.width);
            _labels.Clear();
            // every label claims a box; later (less important) labels that would overlap one are left out
            var taken = new List<Rect>();
            bool Free(Rect q) { foreach (var t in taken) if (t.Overlaps(q)) return false; return true; }
            static float TextW(string text, float size) => text.Length * size * 0.56f + 10;
            float beside = 0;       // where there is nothing any more of the names of the lanes
            for (int i = 0; i < LaneNames.Length; i++)
            {
                string name = LaneNames[i].ToUpperInvariant();
                var l = new Label(name) { pickingMode = PickingMode.Ignore };
                l.AddToClassList("tiny");
                l.style.position = Position.Absolute; l.style.left = 6; l.style.top = 30 + i * laneH + 2;
                // readable even where early history crowds its dots onto the heading
                l.style.backgroundColor = new Color(0.07f, 0.06f, 0.1f, 0.78f);
                l.style.paddingLeft = 3; l.style.paddingRight = 3;
                l.style.borderTopLeftRadius = l.style.borderTopRightRadius = l.style.borderBottomLeftRadius = l.style.borderBottomRightRadius = 3;
                var room = new Rect(6, 30 + i * laneH + 2, TextW(name, 12 * Larger), 14.5f * Larger + 8);
                taken.Add(room);
                beside = Mathf.Max(beside, room.xMax + 2);
                _labels.Add(l);
            }
            Ticks(r.width);
            foreach (var e in _shown) if (e.IsIntervention && _pos.TryGetValue(e.id, out var dot)) taken.Add(new Rect(dot.x - 8.5f, dot.y - 8.5f, 17, 17));
            // name the big moments: the selected one first, then your own acts, then the biggest; never on top of each other
            var cands = new List<SimEvent>();
            foreach (var e in _shown)
                if (e.id == Selected || e.magnitude >= 4 || e.IsIntervention) cands.Add(e);
            cands.Sort((x, y) =>
            {
                int px = x.id == Selected ? 0 : x.IsIntervention ? 1 : 2, py = y.id == Selected ? 0 : y.IsIntervention ? 1 : 2;
                if (px != py) return px.CompareTo(py);
                if (x.magnitude != y.magnitude) return y.magnitude.CompareTo(x.magnitude);
                return y.time.CompareTo(x.time);   // newer first
            });
            int maxNamed = Mathf.Clamp((int)(r.width / 70), 4, 24);
            int named = 0;
            foreach (var e in cands)
            {
                if (named >= maxNamed && e.id != Selected) break;
                if (!_pos.TryGetValue(e.id, out var p) || p.x < 0 || p.x > r.width) continue;
                bool sel = e.id == Selected;
                string text = Shorten(e.title, sel ? 60 : 26);
                float size = Mathf.Round((sel ? 13 : 11) * Larger);
                float w = TextW(text, size), h = size + 6;
                // to the right of the dot, or to the left when it would run off the edge; else just below it
                float left = p.x + 9 + w > r.width ? p.x - 9 - w : p.x + 9;
                var box = new Rect(left, p.y - h * 0.5f, w, h);
                if (left < 2 || !Free(box))
                {
                    var under = new Rect(Mathf.Clamp(p.x - w * 0.5f, 2, Mathf.Max(2, r.width - w - 2)), p.y + 11, w, h);
                    if (under.x < beside && !Free(under)) under.x = Mathf.Min(beside, Mathf.Max(2, r.width - w - 2));
                    if (Free(under) || sel) { box = under; left = under.x; }
                    else continue;
                }
                taken.Add(box);
                named++;
                var l = new Label(text) { pickingMode = PickingMode.Ignore };
                l.AddToClassList(sel ? "gold" : "small");
                l.style.position = Position.Absolute; l.style.left = left; l.style.top = box.y;
                l.style.fontSize = size;
                l.style.backgroundColor = new Color(0.07f, 0.06f, 0.1f, 0.82f);
                l.style.paddingLeft = 4; l.style.paddingRight = 4; l.style.paddingTop = 1; l.style.paddingBottom = 1;
                l.style.borderTopLeftRadius = l.style.borderTopRightRadius = l.style.borderBottomLeftRadius = l.style.borderBottomRightRadius = 3;
                l.style.marginLeft = 0; l.style.marginTop = 0;
                _labels.Add(l);
            }
            MarkDirtyRepaint();
        }

        public static Color BandColour = new Color(0.36f, 0.45f, 0.72f, 0.26f), YourBand = new Color(1f, 0.70f, 0.25f, 0.34f);

        /// <summary>
        /// What "Larger text" does to small words (the style sheet makes 15 px of 12). The chart has to know, because it works out
        /// for itself which of them have room.
        /// </summary>
        static float Larger => GameSettings.LargeText ? 1.25f : 1f;

        static string Shorten(string s, int n) => s.Length <= n ? s : s.Substring(0, n - 1) + "...";

        Color ColorOf(SimEvent e)
        {
            if (e.IsIntervention && _rootHue.TryGetValue(e.id, out var h)) return Palette.RootHues[h];
            if (e.roots.Length > 0 && _rootHue.TryGetValue(e.roots[e.roots.Length - 1], out var h2)) return Palette.RootHues[h2];
            return new Color(0.62f, 0.66f, 0.78f);
        }

        void Draw(MeshGenerationContext ctx)
        {
            var p = ctx.painter2D;
            var r = contentRect;
            if (_w == null || _columns == 0) return;
            float laneH = (r.height - 40) / LaneNames.Length;
            // lane separators
            p.lineWidth = 1;
            p.strokeColor = new Color(1, 1, 1, 0.05f);
            for (int i = 0; i <= LaneNames.Length; i++)
            {
                p.BeginPath(); p.MoveTo(new Vector2(0, 30 + i * laneH)); p.LineTo(new Vector2(r.width, 30 + i * laneH)); p.Stroke();
            }
            p.strokeColor = new Color(1, 1, 1, 0.07f);
            foreach (float x in _ticks) { p.BeginPath(); p.MoveTo(new Vector2(x, 6)); p.LineTo(new Vector2(x, r.height)); p.Stroke(); }
            // "now" line
            float nowX = XOf(_w.Time, r.width);
            p.strokeColor = new Color(1f, 0.8f, 0.45f, 0.35f);
            p.lineWidth = 2;
            p.BeginPath(); p.MoveTo(new Vector2(nowX, 20)); p.LineTo(new Vector2(nowX, r.height)); p.Stroke();

            bool focus = Selected >= 0;
            for (int i = 1; i < LaneNames.Length; i++)
            {
                Band(p, _all, i, laneH, new Color(BandColour.r, BandColour.g, BandColour.b, BandColour.a * (focus ? 0.45f : 1)));
                Band(p, _yours, i, laneH, new Color(YourBand.r, YourBand.g, YourBand.b, YourBand.a * (focus ? 0.45f : 1)));
            }
            // threads
            foreach (var e in _shown)
            {
                if (!_pos.TryGetValue(e.id, out var b)) continue;
                foreach (var c in e.causes)
                {
                    if (!_pos.TryGetValue(c, out var a) || a.x < 0 && b.x < 0 || a.x > r.width && b.x > r.width) continue;
                    bool lit = focus && (e.id == Selected && _ancestry.Contains(c) || _ancestry.Contains(e.id) && _ancestry.Contains(c)
                                          || c == Selected && _descend.Contains(e.id) || _descend.Contains(c) && _descend.Contains(e.id));
                    var col = ColorOf(e);
                    float alpha = focus ? (lit ? 0.95f : 0.06f) : (e.roots.Length > 0 ? 0.55f : 0.18f);
                    p.strokeColor = new Color(Mathf.Min(1, col.r * 0.6f), Mathf.Min(1, col.g * 0.6f), Mathf.Min(1, col.b * 0.6f), alpha);
                    p.lineWidth = lit ? 2.6f : 1.4f;
                    p.BeginPath();
                    p.MoveTo(a);
                    float mx = (a.x + b.x) * 0.5f;
                    p.BezierCurveTo(new Vector2(mx, a.y), new Vector2(mx, b.y), b);
                    p.Stroke();
                }
            }
            // nodes
            foreach (var e in _shown)
            {
                if (!_pos.TryGetValue(e.id, out var c)) continue;
                if (c.x < -10 || c.x > r.width + 10) continue;
                var col = ColorOf(e);
                bool inFocus = !focus || e.id == Selected || _ancestry.Contains(e.id) || _descend.Contains(e.id);
                float rad = e.IsIntervention ? 6.5f : 2.4f + e.magnitude * 0.9f;
                if (e.id == Selected) rad += 3;
                float a = inFocus ? 1 : 0.15f;
                var glow = new Color(Mathf.Min(1, col.r * 0.5f), Mathf.Min(1, col.g * 0.5f), Mathf.Min(1, col.b * 0.5f), 0.25f * a);
                if (e.IsIntervention || e.roots.Length > 0 || e.id == Selected)      // what the player had a hand in glows
                {
                    p.fillColor = glow;
                    p.BeginPath(); p.Arc(c, rad * 2.2f, 0, 360); p.Fill();
                }
                p.fillColor = new Color(Mathf.Min(1, col.r * 0.62f), Mathf.Min(1, col.g * 0.62f), Mathf.Min(1, col.b * 0.62f), a);
                p.BeginPath(); p.Arc(c, rad, 0, 360); p.Fill();
                if (e.turningPoint || e.IsIntervention)
                {
                    p.strokeColor = new Color(1, 0.92f, 0.75f, 0.8f * a);
                    p.lineWidth = 1.5f;
                    p.BeginPath(); p.Arc(c, rad + 3, 0, 360); p.Stroke();
                }
            }
        }

        void OnWheel(WheelEvent evt)
        {
            ZoomAt(evt.localMousePosition.x, evt.delta.y > 0 ? 0.88f : 1.14f);
            evt.StopPropagation();
        }

        void ZoomAt(float x, float by)
        {
            float old = _zoom;
            _zoom = Mathf.Clamp(_zoom * by, 1f, 60f);
            _panX = x - (x - _panX - 40) * (_zoom / old) - 40;
            ClampPan();
            Layout();
        }

        /// <summary>How far apart two fingers are, and what lies between them.</summary>
        bool Pinching(out float apart, out float middle)
        {
            apart = middle = 0;
            if (_fingers.Count < 2) return false;
            var two = new Vector2[2]; int i = 0;
            foreach (var f in _fingers.Values) { two[i++] = f; if (i == 2) break; }
            apart = Mathf.Max(24, Vector2.Distance(two[0], two[1])); middle = (two[0].x + two[1].x) / 2;
            return true;
        }

        void Lift(int pointer)
        {
            _fingers.Remove(pointer);
            if (_fingers.Count == 0) { _dragging = false; return; }
            // one finger stays: it goes on dragging from where it is
            foreach (var f in _fingers.Values) { _dragStart = f; _panStart = _panX; break; }
        }

        void ClampPan()
        {
            float w = contentRect.width;
            float content = (w - 80) * _zoom;
            _panX = Mathf.Clamp(_panX, -(content - (w - 80)), 0);
        }

        void OnDown(PointerDownEvent evt)
        {
            _fingers[evt.pointerId] = evt.localPosition;
            this.CapturePointer(evt.pointerId);
            if (Pinching(out _pinch, out _)) { _moved = true; return; }
            _dragging = true; _moved = false; _dragStart = evt.localPosition; _panStart = _panX;
        }

        void OnMove(PointerMoveEvent evt)
        {
            if (!_dragging) return;
            if (_fingers.ContainsKey(evt.pointerId)) _fingers[evt.pointerId] = evt.localPosition;
            if (Pinching(out float apart, out float middle))
            {
                if (_pinch > 0) ZoomAt(middle, apart / _pinch);
                _pinch = apart;
                return;
            }
            var d = (Vector2)evt.localPosition - _dragStart;
            if (Mathf.Abs(d.x) > 11) _moved = true;   // a thumb never holds quite still
            if (_moved) { _panX = _panStart + d.x; ClampPan(); Layout(); }
        }

        void OnUp(PointerUpEvent evt)
        {
            this.ReleasePointer(evt.pointerId);
            Lift(evt.pointerId);
            if (_moved) return;
            var lp = (Vector2)evt.localPosition;
            int best = -1; float bd = 26;               // the nearest one within reach of a fingertip
            foreach (var kv in _pos)
            {
                float d = Vector2.Distance(kv.Value, lp);
                if (d < bd) { bd = d; best = kv.Key; }
            }
            if (best >= 0) { Select(best); OnSelect?.Invoke(_w.Ledger.Get(best)); }
        }
    }
}
