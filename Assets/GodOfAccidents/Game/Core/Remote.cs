#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using GOA.Sim;
using UnityEngine;
using UnityEngine.UIElements;

namespace GOA.Game
{
    /// <summary>
    /// Plays the real game from a text file while it runs in the editor without a window: every new line of
    /// `commands.txt` is one command, answers go to `answers.txt` and pictures next to them. It can tap, wait, take
    /// pictures at any phone size, film a strip of pictures, list what is on the screen and look for layout mistakes.
    /// Started by GOA.EditorTools.PlayRemote.Run. The commands are in Do(); anything else goes to DevTools.Run.
    /// </summary>
    [DefaultExecutionOrder(32000)]
    public sealed class Remote : MonoBehaviour
    {
        public string Folder;
        /// <summary>A folder laid out like Assets/GodOfAccidents with newer style sheets and shaders in it, for "reimport".</summary>
        public string Newer = "";
        /// <summary>Set by the editor: leaves the game, takes everything that is newer, compiles it and starts the game again.</summary>
        public static Action Renew;
        readonly Queue<string> _todo = new Queue<string>();
        long _read;
        /// <summary>So much of the commands is over and done with.</summary>
        public void From(long read) => _read = read;
        string _half = "";
        float _wait, _looked, _frames, _frameTime;
        double _lastPicture;
        RenderTexture _rt;
        Vector2Int _size = new Vector2Int(618, 1373);
        PanelSettings _panel;
        MethodInfo _update, _repaint, _render;
        string _film; int _filmLeft, _filmAll; float _filmEvery, _filmNext; RenderTexture _strip;
        Bootstrap B => Bootstrap.Instance;
        PowerController _pc;

        void Start()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 30;
            const BindingFlags Any = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            var u = typeof(UIDocument).Assembly.GetType("UnityEngine.UIElements.UIElementsRuntimeUtility");
            var names = new StringBuilder();
            foreach (var m in u.GetMethods(Any)) if (m.Name.Contains("Panels")) names.Append(m).Append("; ");
            _update = u.GetMethod("UpdatePanels", Any, null, Type.EmptyTypes, null);
            foreach (var m in u.GetMethods(Any)) { if (m.Name == "RepaintPanels") _repaint = m; if (m.Name == "RenderOffscreenPanels") _render = m; }
            Profile.Pretend(new ProfileData());   // a new player each time, and nothing of it is kept
            Say("ready. " + SystemInfo.graphicsDeviceName + ". " + names);
        }

        void Say(string s)
        {
            string line = $"[{Time.realtimeSinceStartup:0.0}] {s}\n";
            try { File.AppendAllText(Path.Combine(Folder, "answers.txt"), line); } catch (IOException) { }
            Debug.Log("[GOA remote] " + s);
        }

        void Look()
        {
            var path = Path.Combine(Folder, "commands.txt");
            if (!File.Exists(path)) return;
            using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (f.Length <= _read) return;
            f.Seek(_read, SeekOrigin.Begin);
            var bytes = new byte[f.Length - _read];
            int n = f.Read(bytes, 0, bytes.Length);
            _read += n;
            var parts = (_half + Encoding.UTF8.GetString(bytes, 0, n)).Replace("\r", "").Split('\n');
            _half = parts[parts.Length - 1];
            for (int i = 0; i < parts.Length - 1; i++) if (parts[i].Trim().Length > 0) _todo.Enqueue(parts[i].Trim());
        }

        void Prepare()
        {
            if (_rt != null && _rt.width == _size.x && _rt.height == _size.y) return;
            if (_rt != null) _rt.Release();
            _rt = new RenderTexture(_size.x, _size.y, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "Remote" };
            _rt.Create();
            Frame.Asked = _size;
            B.Rig.Cam.targetTexture = _rt;
            _panel = B.UI.GetComponent<UIDocument>().panelSettings;
            _panel.targetTexture = _rt;
            _panel.clearColor = false;
            _panel.clearDepthStencil = true;
        }

        void LateUpdate()
        {
            if (B == null || B.UI == null || B.Session == null) return;
            if (_pc == null) { _pc = FindAnyObjectByType<PowerController>(); Prepare(); }
            MoveFinger(); MoveSwipe();
            _frames++; _frameTime += Time.unscaledDeltaTime;
            // without a window nothing else holds it back (the setting for it only counts in one), and the computer has other things to do
            double spare = 0.031 - (Time.realtimeSinceStartupAsDouble - _lastPicture);
            if (spare > 0) System.Threading.Thread.Sleep((int)(spare * 1000));
            _lastPicture = Time.realtimeSinceStartupAsDouble;
            Prepare();
            _update?.Invoke(null, null);
            if (_filmLeft > 0) { Film(); return; }
            if (Time.unscaledTime > _looked) { _looked = Time.unscaledTime + 0.2f; Look(); }
            if (Time.unscaledTime < _wait) return;
            while (_todo.Count > 0 && Time.unscaledTime >= _wait && _filmLeft == 0)
            {
                var line = _todo.Dequeue();
                string answer;
                try { answer = Do(line); }
                catch (Exception e) { answer = "ERROR " + (e.InnerException ?? e); }
                Say(line + "  ->  " + answer);
            }
        }

        static float F(string s) => float.Parse(s, CultureInfo.InvariantCulture);

        string Do(string line)
        {
            var a = line.Split(' ');
            switch (a[0])
            {
                case "size": // size <css width> <css height> <picture pixels per css pixel>
                    float k = a.Length > 3 ? F(a[3]) : 1.5f;
                    _size = new Vector2Int(Mathf.RoundToInt(F(a[1]) * k), Mathf.RoundToInt(F(a[2]) * k));
                    Prepare();
                    B.UI.SetSafeInsets(a.Length > 4 ? new Vector4(0, F(a[4]) * k, 0, F(a[5]) * k) : Vector4.zero, k);
                    return _size.ToString();
                case "wait": _wait = Time.unscaledTime + F(a[1]); return "ok";
                case "shot": Render(); Save(_rt, a[1]); return a[1] + ".png " + B.UI.PanelInfo();
                case "bare": B.Rig.Cam.Render(); Save(_rt, a[1]); return a[1] + ".png, without anything on top";   // for a shop window or a link
                case "film": // film <name> <pictures> <seconds between>
                    _film = a[1]; _filmAll = _filmLeft = int.Parse(a[2]); _filmEvery = F(a[3]); _filmNext = 0;
                    return "filming";
                case "tap": return Tap(new Vector2(F(a[1]), F(a[2])));
                case "press": return PressOn(line.Substring(6));
                case "drag": return Drag(a, false);   // drag <seconds> <x> <y> <x> <y> ...: a finger on the village, in pixels of the picture; other commands go on meanwhile
                case "pull": return Drag(a, true);    // the same along the ground of the village, in metres
                case "swipe": return Swipe(a);         // swipe <seconds> <x> <y> <x> <y>: a real finger on a page, for whatever can be scrolled
                case "list": return "\n" + B.UI.Describe(_size.y);
                case "lint": return B.UI.Lint();
                case "at": // where on the picture a spot in the village is: at <x> <z>
                    var p = B.Rig.Cam.WorldToScreenPoint(TerrainBuilder.Ground(F(a[1]), F(a[2])) + Vector3.up);
                    return $"{p.x:0} {_size.y - p.y:0}";
                case "fps":
                    string r = $"{_frames / Mathf.Max(0.001f, _frameTime):0.0} frames a second over {_frameTime:0.0} s"; _frames = _frameTime = 0; return r;
                case "newplayer": Profile.Pretend(new ProfileData()); Codex.Pretend(); GameSettings.ConsentAsked = false; return "never been here before";
                case "tune": return Tune(a[1], a.Length > 2 ? a[2] : "");   // tune Palette.GrassA #557722, tune VillageMap.LampPower 2, tune Atmosphere.NightSky .2,.24,.4
                case "repaint": B.View.Repaint(); return "ok";               // after tuning the colours of the ground
                case "reimport": return Reimport(a);                          // reimport Resources/UI/GOA.uss
                case "paper": return B.UI.LastPaper();                         // the morning paper, however long ago it came
                case "sounds": return FindAnyObjectByType<AudioDirector>().Report();
                case "genius": return Genius();                                // the Forgotten Genius, up to the day before it is won
                case "away": B.PutAway(); return "nobody is looking";          // the page is hidden, and
                case "again": B.TakenUp(); return "here they are";             // seen again
                case "consent": B.UI.ShowConsent(); return "ok";
                case "back": B.UI.GoBack(); return "ok";                       // the back button of a phone
                case "renew": if (Renew == null) return "not from here"; Renew(); return "back in a few minutes";
                case "quit": UnityEditor.EditorApplication.ExitPlaymode(); return "bye";
                default: return DevTools.Run(line);
            }
        }

        // ------------------------------------------------------------------ trying things out

        /// <summary>The Forgotten Genius played well: the tinkerer is distracted beside Wren, and years go by until she is about to build something.</summary>
        string Genius()
        {
            var sc = ScenarioDef.ForgottenGenius;
            for (int day = 0; day < 40; day++)
            {
                if (SimTime.IsHolyDay(day * SimTime.Day)) continue;
                var probe = new World(sc.fixedSeed, sc);
                Citizen ambrose = probe.FindCitizen("Ambrose Pell"), wren = probe.FindCitizen("Wren Ashdown");
                for (double h = 14.9; h < 16; h += 1 / 60.0)
                {
                    probe.AdvanceTo(day * SimTime.Day + (long)(h * SimTime.Hour));
                    if (!probe.IsAwakeOutside(ambrose) || !probe.IsAwakeOutside(wren) || wren.activity.kind != ActivityKind.Play) continue;
                    if (Vec2.Distance(probe.PositionNow(ambrose), probe.PositionNow(wren)) > 9.5f) continue;
                    var t = new Timeline(sc.fixedSeed, sc);
                    t.AdvanceTo(probe.Time);
                    if (!t.Act(PlayerInput.DistractCitizen(ambrose.id)).ok || !System.Linq.Enumerable.Any(t.World.Ledger.Events, e => e.type == SimEventType.Apprenticeship)) continue;
                    while (Challenges.Evaluate(t.World).state == ChallengeState.InProgress) t.AdvanceTo(t.World.Time + SimTime.Day);
                    DevTools.Start(sc.id);
                    var s = B.Session;
                    DevTools.Skip((probe.Time - s.DisplayTime) / SimTime.Hour);
                    s.Timeline.Act(PlayerInput.DistractCitizen(ambrose.id));
                    return DevTools.Skip((t.World.Time - SimTime.Day - s.DisplayTime) / SimTime.Hour) + " " + Challenges.Evaluate(s.World).state;
                }
            }
            return "no such moment";
        }

        /// <summary>Change a number or a colour of the game's while it runs. Without a value it only tells what it is.</summary>
        static string Tune(string name, string value)
        {
            int dot = name.LastIndexOf('.');
            var f = typeof(Remote).Assembly.GetType("GOA.Game." + name.Substring(0, dot))?.GetField(name.Substring(dot + 1), BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (f == null || f.IsLiteral) return "there is nothing like that to tune";
            var was = f.GetValue(null);
            if (value.Length == 0) return was.ToString();
            var n = value[0] == '#' ? null : Array.ConvertAll(value.Split(','), F);
            object now;
            if (f.FieldType == typeof(Color)) now = n != null ? new Color(n[0], n[1], n[2]) : ColorUtility.TryParseHtmlString(value, out var c) ? c : was;
            else if (f.FieldType == typeof(Vector4)) now = new Vector4(n[0], n[1], n[2], n[3]);
            else if (f.FieldType == typeof(int)) now = (int)n[0];
            else now = n[0];
            f.SetValue(null, now);
            return was + "  is now  " + f.GetValue(null);
        }

        string Reimport(string[] files)
        {
            for (int i = 1; i < files.Length; i++)
            {
                string to = "Assets/GodOfAccidents/" + files[i];
                if (Newer.Length > 0 && File.Exists(Path.Combine(Newer, files[i]))) File.Copy(Path.Combine(Newer, files[i]), to, true);
                UnityEditor.AssetDatabase.ImportAsset(to, UnityEditor.ImportAssetOptions.ForceUpdate | UnityEditor.ImportAssetOptions.ForceSynchronousImport);
                if (to.EndsWith(".uss")) B.UI.Restyle();
                if (to.EndsWith(".png")) Mats.BindGround();
                var shader = UnityEditor.AssetDatabase.LoadAssetAtPath<Shader>(to);
                if (shader != null) foreach (var m in UnityEditor.ShaderUtil.GetShaderMessages(shader)) if (m.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error) return files[i] + " line " + m.line + ": " + m.message;
            }
            return "ok";
        }

        // ------------------------------------------------------------------ pictures

        void Render()
        {
            B.Rig.Cam.Render();
            _update?.Invoke(null, null);
            if (_repaint != null) _repaint.Invoke(null, _repaint.GetParameters().Length == 0 ? null : new object[] { true });
            if (_render != null) _render.Invoke(null, null);
        }

        void Save(RenderTexture rt, string name)
        {
            var was = RenderTexture.active;
            RenderTexture.active = rt;
            var t = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            t.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            RenderTexture.active = was;
            File.WriteAllBytes(Path.Combine(Folder, name + ".png"), t.EncodeToPNG());
            Destroy(t);
        }

        /// <summary>Several moments side by side in one picture: how something moves.</summary>
        void Film()
        {
            if (Time.unscaledTime < _filmNext) return;
            _filmNext = Time.unscaledTime + _filmEvery;
            int cols = Mathf.Min(_filmAll, _size.x > _size.y ? 3 : 5), rows = Mathf.CeilToInt(_filmAll / (float)cols), i = _filmAll - _filmLeft;
            if (_strip == null || _strip.width != cols * _size.x || _strip.height != rows * _size.y)
            {
                if (_strip != null) _strip.Release();
                _strip = new RenderTexture(cols * _size.x, rows * _size.y, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                _strip.Create();
            }
            Render();
            int row = rows - 1 - i / cols;   // the first picture goes top left
            Graphics.CopyTexture(_rt, 0, 0, 0, 0, _size.x, _size.y, _strip, 0, 0, i % cols * _size.x, row * _size.y);
            if (--_filmLeft > 0) return;
            Save(_strip, _film);
            Say("filmed " + _film);
        }

        // ------------------------------------------------------------------ fingers

        readonly List<Vector2> _way = new List<Vector2>();
        float _wayTime, _wayFrom; bool _wayOnGround;

        /// <summary>A finger put down, moved from one spot to the next in equal times, and lifted while it still moves. Naming the last spot twice holds it still first.</summary>
        string Drag(string[] a, bool ground)
        {
            _way.Clear();
            for (int i = 2; i + 1 < a.Length; i += 2) _way.Add(new Vector2(F(a[i]), F(a[i + 1])));
            if (_way.Count < 2) return "from where to where?";
            _wayTime = F(a[1]); _wayFrom = Time.unscaledTime; _wayOnGround = ground;
            return "finger down";
        }

        void MoveFinger()
        {
            if (_way.Count == 0) return;
            float t = Time.unscaledTime - _wayFrom, u = Mathf.Clamp01(t / Mathf.Max(0.01f, _wayTime)) * (_way.Count - 1);
            int i = Mathf.Min((int)u, _way.Count - 2);
            var p = Vector2.Lerp(_way[i], _way[i + 1], u - i);
            if (_wayOnGround) p = B.Rig.Cam.WorldToScreenPoint(TerrainBuilder.Ground(p.x, p.y) + Vector3.up * 0.3f); else p.y = _size.y - p.y;
            _pc.Pretend(p, t < _wayTime);
            if (t >= _wayTime) _way.Clear();
        }

        VisualElement _swiped; Vector2 _swipeFrom, _swipeTo; float _swipeAt, _swipeTime;

        /// <summary>A finger on a page, not a mouse: only a finger pulls what is on it along.</summary>
        string Swipe(string[] a)
        {
            _swipeTime = F(a[1]); _swipeFrom = new Vector2(F(a[2]), F(a[3])); _swipeTo = new Vector2(F(a[4]), F(a[5])); _swipeAt = Time.unscaledTime;
            _swiped = B.UI.ElementAt(_swipeFrom);
            if (_swiped == null) return "nothing is there";
            Touched(_swipeFrom, UnityEngine.TouchPhase.Began);
            return "finger on " + string.Join(".", _swiped.GetClasses());
        }

        void MoveSwipe()
        {
            if (_swiped == null) return;
            float u = Mathf.Clamp01((Time.unscaledTime - _swipeAt) / Mathf.Max(0.01f, _swipeTime));
            Touched(Vector2.Lerp(_swipeFrom, _swipeTo, u), UnityEngine.TouchPhase.Moved);
            if (u < 1) return;
            Touched(_swipeTo, UnityEngine.TouchPhase.Ended);
            _swiped = null;
        }

        void Touched(Vector2 at, UnityEngine.TouchPhase phase)
        {
            if (_swiped.panel == null) return;      // (its page has been closed in the meantime)
            var touch = new UnityEngine.Touch { fingerId = 0, position = at * (_swiped.panel.visualTree.worldBound.height / _size.y), phase = phase, type = TouchType.Direct, tapCount = 1 };
            using EventBase e = phase == UnityEngine.TouchPhase.Began ? PointerDownEvent.GetPooled(touch) : phase == UnityEngine.TouchPhase.Moved ? PointerMoveEvent.GetPooled(touch) : PointerUpEvent.GetPooled(touch);
            e.target = _swiped; _swiped.SendEvent(e);
        }

        /// <summary>A tap at a spot of the picture (pixels from the top left): on the interface if something is there, else in the village.</summary>
        string Tap(Vector2 at)
        {
            var hit = B.UI.ElementAt(at);
            if (hit != null) return Press(hit, at);
            _pc.TapAt(new Vector2(at.x, _size.y - at.y));
            return "in the village";
        }

        /// <summary>
        /// A finger put down, and taken away again a tenth of a second later. The game goes on in between, and what it does then can
        /// change what the press means at its end: with a click that has no length, nobody finds out.
        /// </summary>
        string Press(VisualElement hit, Vector2 at)
        {
            _swiped = hit; _swipeFrom = _swipeTo = at; _swipeAt = Time.unscaledTime; _swipeTime = 0.1f;
            Touched(at, UnityEngine.TouchPhase.Began);
            _wait = Mathf.Max(_wait, Time.unscaledTime + 0.16f);     // (what comes next waits until the finger is gone)
            var b = hit as Button ?? hit.GetFirstAncestorOfType<Button>();
            return b != null ? "button \"" + b.text + "\"" : "element " + string.Join(".", hit.GetClasses()) + " \"" + (hit as TextElement)?.text + "\"";
        }

        /// <summary>For what no finger reaches: it lies further down on a page that scrolls, or under something else.</summary>
        static string Click(VisualElement hit)
        {
            for (var v = hit; v != null; v = v.parent)
                if (v is Button b)
                {
                    using var e = NavigationSubmitEvent.GetPooled();
                    e.target = b; b.SendEvent(e);
                    return "button \"" + b.text + "\"";
                }
            using (var c = EventBase<ClickEvent>.GetPooled()) { c.target = hit; hit.SendEvent(c); }
            return "element " + string.Join(".", hit.GetClasses()) + " \"" + (hit as TextElement)?.text + "\"";
        }

        /// <summary>Press whatever carries these words.</summary>
        string PressOn(string words)
        {
            var hit = B.UI.WithText(words);
            if (hit == null) return "nothing says \"" + words + "\"";
            var at = hit.worldBound.center * (_size.y / hit.panel.visualTree.worldBound.height);
            var top = B.UI.ElementAt(at);
            return top == hit || top != null && (top.Contains(hit) || hit.Contains(top)) ? Press(top, at) : Click(hit) + ", which no finger reaches";
        }
    }

    public sealed partial class UIRoot
    {
        static bool Seen(VisualElement v) => Shown(v) && v.worldBound.width > 0.5f && v.worldBound.height > 0.5f;

        static bool Shown(VisualElement v)
        {
            for (var p = v; p != null; p = p.parent)
                if (p.resolvedStyle.display == DisplayStyle.None || p.resolvedStyle.visibility == Visibility.Hidden || p.resolvedStyle.opacity < 0.05f) return false;
            return true;
        }

        /// <summary>Puts a style sheet that has just been imported again to use.</summary>
        public void Restyle()
        {
            _root.styleSheets.Clear();
            _root.styleSheets.Add(UnityEditor.AssetDatabase.LoadAssetAtPath<StyleSheet>("Assets/GodOfAccidents/Resources/UI/GOA.uss"));
        }

        float PerUnit(int pictureHeight) => pictureHeight / _root.worldBound.height;

        public string LastPaper()
        {
            if (_paper == null) return "there has been no paper yet";
            ShowPaper(_paper);
            return _paper.stories.Count + " stories, " + _paper.stars + " stars, " + _paper.points + " points";
        }

        public string PanelInfo() => $"(interface {_root.worldBound.width:0}x{_root.worldBound.height:0} units, {string.Join(" ", _root.GetClasses())})";

        public VisualElement ElementAt(Vector2 picture)
        {
            var hit = _root.panel.Pick(picture / PerUnit(Frame.Height));
            return hit == null || hit == _root || IsLayer(hit) ? null : hit;
        }

        public VisualElement WithText(string words)
        {
            // the very words first, then whatever begins with them, then whatever has them in it
            VisualElement same = null, begins = null, has = null;
            _root.Query<TextElement>().ForEach(t =>
            {
                if (!Seen(t)) return;
                int at = t.text.IndexOf(words, StringComparison.OrdinalIgnoreCase);
                if (at < 0) return;
                if (t.text.Length == words.Length) same ??= t; else if (at == 0) begins ??= t; else has ??= t;
            });
            return same ?? begins ?? has;
        }

        /// <summary>Every visible word and button with its place on the picture.</summary>
        public string Describe(int pictureHeight)
        {
            float k = PerUnit(pictureHeight);
            var sb = new StringBuilder();
            _root.Query<VisualElement>().ForEach(v =>
            {
                var t = v as TextElement;
                bool orb = v.ClassListContains("power") || v.ClassListContains("badge") || v is Button;
                if ((t == null || t.text.Length == 0) && !orb || !Seen(v)) return;
                var r = v.worldBound;
                sb.Append($"  {r.x * k:0},{r.y * k:0} {r.width * k:0}x{r.height * k:0}  {string.Join(".", v.GetClasses())}  {(t != null ? "\"" + t.text.Replace("\n", " / ") + "\"" : "")}\n");
            });
            return sb.ToString();
        }

        /// <summary>Looks for layout mistakes: panels on top of each other, words cut off, things off the screen, buttons too small for a finger.</summary>
        public string Lint()
        {
            var bad = new List<string>();
            var screen = _root.worldBound;
            string Name(VisualElement v) => string.Join(".", v.GetClasses()) + ((v as TextElement)?.text is string s && s.Length > 0 ? " \"" + s.Substring(0, Math.Min(26, s.Length)) + "\"" : "");
            // the outermost things with a background of their own
            var blocks = new List<VisualElement>();
            void Walk(VisualElement v)
            {
                if (!Shown(v)) return;
                var b = v.worldBound;
                bool full = b.width > screen.width * 0.97f && b.height > screen.height * 0.9f;
                // (something squeezed to nothing has no size of its own, but what is in it is drawn all the same)
                if (Seen(v) && v.resolvedStyle.backgroundColor.a > 0.25f && !full) { if (!v.ClassListContains("letterbox")) blocks.Add(v); return; }
                foreach (var c in v.Children()) Walk(c);
            }
            Walk(_modal.childCount > 0 ? _modal : _root);
            for (int i = 0; i < blocks.Count; i++)
                for (int j = i + 1; j < blocks.Count; j++)
                {
                    if (blocks[i].ClassListContains("badge") || blocks[j].ClassListContains("badge")) continue; // they belong to the village
                    Rect p = blocks[i].worldBound, q = blocks[j].worldBound;
                    float w = Mathf.Min(p.xMax, q.xMax) - Mathf.Max(p.xMin, q.xMin), h = Mathf.Min(p.yMax, q.yMax) - Mathf.Max(p.yMin, q.yMin);
                    if (w > 3 && h > 3) bad.Add($"{Name(blocks[j])} covers {w:0}x{h:0} of {Name(blocks[i])}");
                }
            _root.Query<VisualElement>().ForEach(v =>
            {
                if (!Seen(v) || (_modal.childCount > 0 && !_modal.Contains(v))) return;
                var r = v.worldBound;
                bool scrolls = false; Rect page = default;
                for (var p = v.parent; p != null; p = p.parent) if (p is ScrollView s) { scrolls = true; page = s.contentViewport.worldBound; }
                bool word = v.ClassListContains("word") || v.ClassListContains("badge") || (v.parent != null && v.parent.ClassListContains("badge")) || v == _floatName || v == _arrow || v == _snapLabel;
                if (v is TextElement t && t.text.Length > 0 && !word)
                {
                    if (!scrolls && (r.xMin < screen.xMin - 1 || r.xMax > screen.xMax + 1 || r.yMin < screen.yMin - 1 || r.yMax > screen.yMax + 1)) bad.Add($"{Name(v)} runs off the screen");
                    if (scrolls && (r.xMax > page.xMax + 1 || r.xMin < page.xMin - 1)) bad.Add($"{Name(v)} is cut off at the side of its page (up to {r.xMax:0}, the page to {page.xMax:0})");
                    var need = t.MeasureTextSize(t.text, t.contentRect.width, t.resolvedStyle.whiteSpace == WhiteSpace.Normal ? VisualElement.MeasureMode.AtMost : VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined);
                    // (words that fit to a hair are measured as if they had to be broken)
                    if (need.y > t.contentRect.height + 3.5f)
                    {
                        var hair = t.MeasureTextSize(t.text, t.contentRect.width + 1.5f, VisualElement.MeasureMode.AtMost, 0, VisualElement.MeasureMode.Undefined);
                        if (hair.y <= t.contentRect.height + 3.5f) need = hair;
                    }
                    if (need.x > t.contentRect.width + 2.5f || need.y > t.contentRect.height + 3.5f) bad.Add($"{Name(v)} is cut off (needs {need.x:0}x{need.y:0}, has {t.contentRect.width:0}x{t.contentRect.height:0})");
                    if (v.ClassListContains("power-name") && v.parent != null)
                    {
                        // a round button is narrower where its name stands than across the middle
                        var o = v.parent.worldBound; float down = Mathf.Abs(r.center.y - o.center.y) + r.height * 0.2f;
                        float room = 2 * (Mathf.Sqrt(Mathf.Max(0, o.width * o.width / 4 - down * down)) - 2);
                        if (need.x > room) bad.Add($"{Name(v)} runs over the edge of its round button ({need.x:0}, has {room:0})");
                    }
                    for (var p = v.parent; p != null && !scrolls; p = p.parent)
                        if ((p.ClassListContains("leftcol") || p.ClassListContains("chronicle") || p.ClassListContains("chips") || p.ClassListContains("codex-card")) && !p.worldBound.Contains(r.center)) { bad.Add($"{Name(v)} is hidden by {Name(p)}"); break; }
                }
                if ((v is Button || v.ClassListContains("power") || v.ClassListContains("pick-row") || v.ClassListContains("rank")) && (r.width < 35 || r.height < 33)) bad.Add($"{Name(v)} is only {r.width:0}x{r.height:0} to hit");
            });
            return bad.Count == 0 ? "clean" : bad.Count + " findings\n  " + string.Join("\n  ", bad);
        }
    }
}
#endif
