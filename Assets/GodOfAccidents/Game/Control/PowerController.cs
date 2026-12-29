using System;
using GOA.Sim;
using UnityEngine;
using UnityEngine.InputSystem;
using PlayerInput = GOA.Sim.PlayerInput;

namespace GOA.Game
{
    /// <summary>
    /// Turns pointer gestures into divine interventions. Each power has its own gesture:
    /// Nudge = drag a small object (or tap the lantern / cart chock), Gust = press and drag a direction,
    /// Distract = tap a villager, Drop = tap a spot for the crow, a miracle = tap where it should happen.
    /// With no power selected a tap sets off a toy or a pebble at once, and inspects everything else.
    ///
    /// That is how it goes in a challenge and in a round against the clock. In a free village the player's own hand does
    /// the work: whatever is under the finger is held and thrown (see <see cref="Hand"/>), and a power stays under the finger
    /// for as long as it is down. A wind is swiped, a light is led about, the crow and the miracles come down where one lets go.
    /// </summary>
    [DefaultExecutionOrder(-10)]     // whoever moves the camera has to know already that the finger is busy
    public sealed class PowerController : MonoBehaviour
    {
        public PowerType? Active;
        public GameSession Session;
        public CameraRig Rig;
        public WorldView View;
        public Hand Hand;
        public Func<Vector2, bool> IsOverUI = _ => false;
        public Func<bool> PressBeganOnUI = () => false;
        float _blockUntil;
        public bool Captured { get; private set; }
        /// <summary>Whether the number keys pick a power.</summary>
        public bool Keys = true;
        /// <summary>The powers there are buttons for, in their order.</summary>
        public System.Collections.Generic.IReadOnlyList<PowerType> Offered = All;
        static readonly PowerType[] All = { PowerType.Nudge, PowerType.Gust, PowerType.Distract, PowerType.Beckon, PowerType.Drop };
        static readonly PowerType[] ByFinger = { PowerType.Gust, PowerType.Distract, PowerType.Drop };
        /// <summary>In a free village pushing is done by hand, and one light both stops people and leads them.</summary>
        public static System.Collections.Generic.IReadOnlyList<PowerType> For(World w, bool round) => w != null && w.Mischief && !round ? ByFinger : All;
        /// <summary>Where the finger is now, or was last; and whether it is a finger, not a mouse.</summary>
        public Vector2 PointerAt { get; private set; }
        public bool ByTouch { get; private set; }
        public event Action<PickResult> OnSelect;
        /// <summary>What to do next with the power in hand; null: there is nothing to do any more.</summary>
        public event Action<string> OnHint;
        /// <summary>A finger came down on the village itself, not on a button.</summary>
        public event Action OnPress;

        Vector2 _downScreen;
        Vector3 _downWorld;
        int _dragProp = -1;
        int _beckonFirst = -1;   // Beckon: the villager chosen to walk over (first tap)
        bool _pressed;
        bool _byHand;            // the hand has the finger
        bool _shoving;           // in a challenge: the finger is pushing something, without a power having been chosen
        LineRenderer _line;
        Transform _ghost;
        Transform _hover, _area;
        Material _lineMat, _hoverMat, _areaMat;

        public void Init()
        {
            var go = new GameObject("PowerPreview");
            go.transform.SetParent(transform, false);
            _line = go.AddComponent<LineRenderer>();
            _lineMat = Mats.NewGlow(new Color(1.6f, 1.2f, 0.5f), 2.5f, 6);
            _line.material = _lineMat;
            _line.widthMultiplier = 0.35f;
            _line.positionCount = 0;
            _line.textureMode = LineTextureMode.Stretch;
            _line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var g = new GameObject("Ghost") { layer = Fx.Signs };
            g.transform.SetParent(transform, false);
            g.AddComponent<MeshFilter>().sharedMesh = Fx.Ring(0.6f, 1f, 40);
            var mr = g.AddComponent<MeshRenderer>();
            mr.sharedMaterial = Mats.NewGlow(new Color(1.6f, 1.2f, 0.5f), 3, 10);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _ghost = g.transform; _ghost.gameObject.SetActive(false);
            var h = new GameObject("Hover") { layer = Fx.Signs };
            h.transform.SetParent(transform, false);
            h.AddComponent<MeshFilter>().sharedMesh = Fx.Ring(0.75f, 1f, 40);
            var hr = h.AddComponent<MeshRenderer>();
            _hoverMat = Mats.NewGlow(new Color(0.6f, 1.1f, 1.6f), 1.5f, 8);
            hr.sharedMaterial = _hoverMat;
            hr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _hover = h.transform; _hover.gameObject.SetActive(false);
            // how far a miracle reaches
            var a = new GameObject("Area") { layer = Fx.Signs };
            a.transform.SetParent(transform, false);
            a.AddComponent<MeshFilter>().sharedMesh = Fx.Ring(0.955f, 1f, 72);
            var ar = a.AddComponent<MeshRenderer>();
            _areaMat = Mats.NewGlow(Color.white, 1.5f, 18);
            ar.sharedMaterial = _areaMat;
            ar.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _area = a.transform; _area.gameObject.SetActive(false);
        }

        public void Select(PowerType? p)
        {
            Active = Active == p ? null : p;
            _beckonFirst = -1;
            if (Active.HasValue || !_byHand) Cancel();     // what the finger is in the middle of goes on (a light that somebody follows)
            // (what is only foreseen goes its own way, and no finger leads it)
            OnHint?.Invoke(Active.HasValue ? Free && !Session.GlimpseArmed ? FingerHint(Active.Value) : HintFor(Active.Value) : null);
        }

        bool Free => Hand != null && Hand.On;

        public static string HintFor(PowerType p) => p switch
        {
            PowerType.Nudge => "Tap anything ringed: barrels, the goat gate, the bell... or a pebble, to roll it into somebody's path (drag to aim it yourself).",
            PowerType.Gust => "Press where the wind should start, then drag the direction it blows.",
            PowerType.Distract => "Tap a villager who is outdoors. A glimmer will stop them in their tracks.",
            PowerType.Drop => "Tap somebody's head, or a spot on the ground. The crow will drop whatever it is carrying.",
            PowerType.Beckon => "Tap a villager, then tap the person they should go and talk to. The first walks over and they meet.",
            _ => World.IsMiracle(p) ? Miracles.Of(p).hint : ""
        };

        /// <summary>The same in a free village, where a power stays under the finger.</summary>
        public static string FingerHint(PowerType p) => p switch
        {
            PowerType.Gust => "Swipe across the village: the wind goes the way your finger goes.",
            PowerType.Distract => "Put your finger down beside somebody. They stop, and follow the light wherever you lead it.",
            PowerType.Drop => "Hold your finger on the village: the crow comes. Take it over somebody's head, and let go.",
            _ => World.IsMiracle(p) ? Miracles.Of(p).hold : HintFor(p)
        };

        /// <summary>So many units of the interface as pixels, for the hand.</summary>
        public float Reach(float r) => Px(r);

        /// <summary>Touch targets in screen pixels, grown on large or high-density screens (about 44pt minimum).</summary>
        static float Px(float r) => r * Mathf.Max(1f, Mathf.Min(Frame.Width, Frame.Height) / 640f);

        readonly System.Collections.Generic.Dictionary<PowerType, Texture2D> _cursors = new System.Collections.Generic.Dictionary<PowerType, Texture2D>();
        PowerType? _cursorFor = (PowerType)(-1);

        static Texture2D MakeCursor(Color c)
        {
            const int S = 32;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float d = Mathf.Sqrt((x - 15.5f) * (x - 15.5f) + (y - 15.5f) * (y - 15.5f));
                    float ring = Mathf.Clamp01(1.5f - Mathf.Abs(d - 11.5f));
                    float halo = Mathf.Clamp01(1.5f - Mathf.Abs(d - 13.5f)) * 0.6f;
                    float dot = Mathf.Clamp01(3f - d);
                    float a = Mathf.Max(ring, dot);
                    var col = Color.Lerp(new Color(0, 0, 0, halo), new Color(c.r, c.g, c.b, 1), a);
                    px[y * S + x] = col;
                }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }

        void UpdateCursor()
        {
            var want = Session != null && Session.AcceptsInput ? Active : null;
            if (want == _cursorFor) return;
            _cursorFor = want;
            if (!want.HasValue) { Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto); return; }
            if (!_cursors.TryGetValue(want.Value, out var tex)) _cursors[want.Value] = tex = MakeCursor(ColorOf(want.Value));
            Cursor.SetCursor(tex, new Vector2(16, 16), CursorMode.Auto);
        }

        static Color ColorOf(PowerType p)
        {
            var c = p switch
            {
                PowerType.Nudge => new Color(1f, 0.85f, 0.4f), PowerType.Gust => new Color(0.6f, 0.9f, 1f), PowerType.Distract => new Color(0.85f, 0.6f, 1f),
                PowerType.Drop => new Color(0.75f, 0.75f, 0.8f), PowerType.Beckon => new Color(1f, 0.6f, 0.45f), _ => Miracles.Of(p).color,
            };
            float m = Mathf.Max(1f, c.maxColorComponent);
            return new Color(c.r / m, c.g / m, c.b / m);
        }

        void Cancel()
        {
            if (_byHand) { _byHand = false; Hand.Drop(); }
            EndShove();
            if (View) View.CrowOver = null;
            _pressed = false; Captured = false; _dragProp = -1;
            _line.positionCount = 0;
            _ghost.gameObject.SetActive(false);
            _area.gameObject.SetActive(false);
        }

        // automatic play-throughs have no finger, so they pretend one
        Vector2 _fakeAt; bool _fakeOn, _fakeWas, _fakeUsed;
        /// <summary>A finger that is not there: where it is, and whether it is down.</summary>
        public void Pretend(Vector2 at, bool down) { _fakeAt = at; _fakeOn = down; _fakeUsed = true; }

        bool PointerState(out Vector2 pos, out bool down, out bool held, out bool up)
        {
            if (_fakeUsed)
            {
                pos = _fakeAt; down = _fakeOn && !_fakeWas; held = _fakeOn; up = !_fakeOn && _fakeWas;
                _fakeWas = _fakeOn;
                if (!_fakeOn && !up) _fakeUsed = false;
                ByTouch = true;
                return true;
            }
            pos = default; down = held = up = false;
            var ts = Touchscreen.current;
            if (ts != null)
            {
                int pressed = 0;
                foreach (var t in ts.touches) if (t.press.isPressed) pressed++;
                if (pressed >= 2) { if (_pressed) Cancel(); return false; }
                var p = ts.primaryTouch;
                if (p.press.isPressed || p.press.wasReleasedThisFrame)
                {
                    pos = p.position.ReadValue();
                    down = p.press.wasPressedThisFrame; held = p.press.isPressed; up = p.press.wasReleasedThisFrame;
                    ByTouch = true;
                    return true;
                }
            }
            var m = Mouse.current;
            if (m != null)
            {
                pos = m.position.ReadValue();
                down = m.leftButton.wasPressedThisFrame; held = m.leftButton.isPressed; up = m.leftButton.wasReleasedThisFrame;
                if (down || held || up || Pointer.current == m) { ByTouch = false; return true; }
            }
            // the very first touch on some phones arrives before a Touchscreen exists: fall back to the generic pointer
            var pt = Pointer.current;
            if (pt == null) return m != null;
            pos = pt.position.ReadValue();
            down = pt.press.wasPressedThisFrame; held = pt.press.isPressed; up = pt.press.wasReleasedThisFrame;
            return true;
        }

        void Update()
        {
            if (View) View.Armed = Session != null && Session.AcceptsInput ? Active : null;
            UpdateCursor();
            if (Session == null || Session.Timeline == null || !Session.AcceptsInput) { Cancel(); _hover.gameObject.SetActive(false); _blockUntil = Time.unscaledTime + 0.15f; return; }
            var kb = Keyboard.current;
            if (kb != null && Keys)
            {
                for (int i = 0; i < Offered.Count; i++) if (kb[Key.Digit1 + i].wasPressedThisFrame) Select(Offered[i]);   // the order of the bar
            }
            // Beckon: keep the first chosen villager ringed while the second is picked
            if (Active == PowerType.Beckon && _beckonFirst >= 0)
            {
                var fc = View.World.GetCitizen(_beckonFirst);
                if (fc == null || !View.World.IsAwakeOutside(fc)) { _beckonFirst = -1; _ghost.gameObject.SetActive(false); OnHint?.Invoke(HintFor(PowerType.Beckon)); }
                else
                {
                    _ghost.gameObject.SetActive(true);
                    _ghost.position = View.PositionOf(PickKind.Citizen, _beckonFirst, Session.DisplayTime) + Vector3.up * 0.12f;
                    _ghost.localScale = new Vector3(1.4f, 1, 1.4f);
                }
            }
            if (!PointerState(out var pos, out bool down, out bool held, out bool up)) { HasSnap = false; return; }
            PointerAt = pos;
            // the crow would be hidden by the very finger that holds it
            if (ByTouch && Free && Active == PowerType.Drop) pos.y += Px(44);
            var cam = Rig.Cam;
            double t = Session.DisplayTime;
            UpdateHover(cam, pos, t);
            // on touch there is no hover: the snapped target shows while the finger is down
            UpdateSnap(cam, pos, !ByTouch || held);
            if (Free && _pressed && held && Active == PowerType.Drop && HasSnap) View.CrowOver = SnapWorld;

            if (down)
            {
                // a press on a button (or in the instant a dialog closes) never reaches the world behind it
                if (IsOverUI(pos) || PressBeganOnUI() || Time.unscaledTime < _blockUntil) return;
                _pressed = true;
                OnPress?.Invoke();
                _downScreen = pos;
                TerrainBuilder.Raycast(cam.ScreenPointToRay(pos), out _downWorld);
                if (Free && Active != PowerType.Nudge && Active != PowerType.Beckon)
                {
                    if (Active == null) Captured = _byHand = Hand.Press(pos);
                    else if (Active == PowerType.Distract) { Captured = _byHand = true; Hand.Light(); }
                    else if (!Ready(Active.Value)) Captured = false;
                    else if (World.IsMiracle(Active.Value)) { Captured = _byHand = true; Hand.Call(Active.Value); }
                    else Captured = true;
                    if (Active.HasValue && !Captured) { Cancel(); return; }
                }
                else if (Active == PowerType.Nudge)
                {
                    var pick = View.Pick(cam, pos, t, true, Px(64));
                    if (pick.kind == PickKind.Prop)
                    {
                        var p = View.World.GetProp(pick.id);
                        if (p != null && (p.type == PropType.Pebble || p.type == PropType.GroundItem)) { _dragProp = p.id; Captured = true; }
                        else if (p != null) { Captured = true; }
                    }
                }
                else if (Active == PowerType.Gust) Captured = true;
                else if (Active == null && !View.World.Mischief)
                {
                    // in a challenge, too, a push is a push with the finger, and takes no button first
                    var pick = View.Pick(cam, pos, t, true, Px(40));
                    if (pick.kind == PickKind.Prop && View.World.GetProp(pick.id) is Prop p && (Rolls(p) || (p.state == 0 && (p.type == PropType.Lantern || p.type == PropType.Cart)))) { _dragProp = p.id; Captured = true; }
                }
            }

            if (_pressed && held)
            {
                if (Active == PowerType.Nudge && _dragProp >= 0) PreviewNudge(cam, pos);
                else if (Active == PowerType.Gust) PreviewGust(cam, pos);
                else if (Active == null && _dragProp >= 0) PreviewShove(pos);
            }

            if (_pressed && up)
            {
                bool tap = Vector2.Distance(pos, _downScreen) < Px(16);
                if (_byHand)
                {
                    _byHand = false;
                    if (Hand.LetGo()) Touched(cam, pos, t);
                }
                else Release(cam, pos, tap || (Free && Captured), t);
                Cancel();
            }
        }

        /// <summary>Whether a power that is about to be used can be: it says so when the finger comes down, not when it is lifted.</summary>
        bool Ready(PowerType p)
        {
            var w = Session.Timeline.World;
            string no = World.IsMiracle(p) ? Session.Score.Charged ? null : "Cause a little more trouble first: the miracle bar is not full."
                : w.Energy + 1e-4f < World.CostOf(p) ? "Not enough divine energy yet. It comes back by itself." : null;
            if (p == PowerType.Drop) foreach (var b in w.Birds) if (!b.landed) no = "The crow is on its way already.";
            if (no != null) OnHint?.Invoke(no);
            return no == null;
        }

        /// <summary>
        /// Only a tap, on something that wants to be held. Somebody who stands nearer to the finger was meant instead.
        /// </summary>
        void Touched(Camera cam, Vector2 pos, double t)
        {
            if (View.SnapCitizen(cam, pos, Px(30), c => View.World.IsAwakeOutside(c), out int id, out var at)) { OnSelect?.Invoke(new PickResult { kind = PickKind.Citizen, id = id, point = at }); return; }
            Hand.Tapped();
        }

        void UpdateHover(Camera cam, Vector2 pos, double t)
        {
            if (Snaps(Active)) return; // snapped targeting draws the ring
            _hoverMat.SetColor("_Color", new Color(0.6f, 1.1f, 1.6f));
            if (ByTouch || IsOverUI(pos) || _pressed) { _hover.gameObject.SetActive(false); return; }     // (a finger that has been lifted points at nothing)
            var pick = View.Pick(cam, pos, t, Active == PowerType.Nudge, Px(56));
            bool valid = pick.kind == PickKind.Citizen && (Active == null || Active == PowerType.Distract)
                      || pick.kind == PickKind.Prop && (Active == null || Active == PowerType.Nudge)
                      || pick.kind == PickKind.Building && Active == null;
            _hover.gameObject.SetActive(valid);
            if (valid)
            {
                if (pick.kind == PickKind.Prop && Free) _hoverMat.SetColor("_Color", new Color(1.5f, 1.2f, 0.6f));   // this can be taken
                float r = pick.kind == PickKind.Building ? 5 : 1.1f;
                var p = pick.kind == PickKind.Building ? TerrainBuilder.Ground(View.World.GetBuilding(pick.id).pos) : TerrainBuilder.Ground(pick.point.x, pick.point.z);
                _hover.position = p + Vector3.up * 0.1f;
                _hover.localScale = new Vector3(r, 1, r);
            }
        }


        // ------------------------------------------------------------------ snapped targeting (Distract, Beckon, Drop, miracles)

        static bool Snaps(PowerType? p) => p == PowerType.Distract || p == PowerType.Drop || p == PowerType.Beckon || (p.HasValue && World.IsMiracle(p.Value));

        /// <summary>The target a tap would hit right now, shown before confirming.</summary>
        public bool HasSnap { get; private set; }
        public Vector3 SnapWorld { get; private set; }
        public string SnapLabel { get; private set; } = "";
        int _snapId = -1;
        Vector3 _snapAt;

        bool SnapTarget(Camera cam, Vector2 pos, out int id, out Vector3 at, out string label)
        {
            var w = View.World;
            id = -1; at = default; label = "";
            if (Active == PowerType.Distract)
            {
                if (!View.SnapCitizen(cam, pos, Px(110), c => w.IsAwakeOutside(c) && c.activity.kind != ActivityKind.Distracted, out id, out at)) return false;
                label = Free ? "Lead " + w.GetCitizen(id).firstName : "Distract " + w.GetCitizen(id).Name;
                return true;
            }
            if (Active == PowerType.Beckon)
            {
                var first = _beckonFirst >= 0 ? w.GetCitizen(_beckonFirst) : null;
                var firstPos = first != null ? w.PositionNow(first) : default;
                if (!View.SnapCitizen(cam, pos, Px(110), c => w.IsAwakeOutside(c) && !c.offMapResident && (first == null || (c.id != first.id && Vec2.Distance(w.PositionNow(c), firstPos) <= World.BeckonRange)), out id, out at)) return false;
                label = first == null ? "Beckon " + w.GetCitizen(id).Name : $"Send {first.firstName} to {w.GetCitizen(id).Name}";
                return true;
            }
            if (Active == PowerType.Drop)
            {
                // drop at a villager's feet if one is near the pointer, so they will find it; else on the ground
                if (View.SnapCitizen(cam, pos, Px(90), c => w.IsAwakeOutside(c), out id, out var feet))
                {
                    if (w.Mischief) { at = feet; label = Free ? $"Let go: on {w.GetCitizen(id).firstName}" : $"Drop on {w.GetCitizen(id).Name}"; return true; }
                    at = feet + (cam.transform.position - feet).normalized * 1.2f; at.y = feet.y;
                    label = "Drop beside " + w.GetCitizen(id).Name;
                }
                else if (TerrainBuilder.Raycast(cam.ScreenPointToRay(pos), out at)) label = Free ? "" : "Drop here";
                else return false;
                if (Vector2.Distance(new Vector2(at.x, at.z), new Vector2(VillageLayout.OakPos.x, VillageLayout.OakPos.z)) > 140) { label = "Too far from the crow's oak"; return true; }
                return true;
            }
            if (Active.HasValue && World.IsMiracle(Active.Value))
            {
                if (!TerrainBuilder.Raycast(cam.ScreenPointToRay(pos), out at)) return false;
                var m = Miracles.Of(Active.Value);
                int n = 0;
                foreach (var c in w.Citizens) if (w.IsAwakeOutside(c) && Vec2.Distance(w.PositionNow(c), new Vec2(at.x, at.z)) <= (Free ? Hand.ReachOf(m.power) : m.radius)) n++;
                label = m.power == PowerType.Stampede ? m.name : $"{m.name}  ·  {(n == 0 ? "nobody here" : n == 1 ? "1 villager" : n + " villagers")}";
                return true;
            }
            return false;
        }

        void UpdateSnap(Camera cam, Vector2 pos, bool pointerActive)
        {
            HasSnap = false;
            bool miracle = Active.HasValue && World.IsMiracle(Active.Value);
            if (!miracle && _area.gameObject.activeSelf) _area.gameObject.SetActive(false);
            // (what the hand is leading about already needs no ring under the next person)
            if (_byHand && Snaps(Active)) { _snapId = -1; _area.gameObject.SetActive(false); _hover.gameObject.SetActive(false); return; }
            if (!pointerActive || IsOverUI(pos) || !Snaps(Active)) { _snapId = -1; _area.gameObject.SetActive(false); return; }
            if (!SnapTarget(cam, pos, out _snapId, out _snapAt, out var label)) { _snapId = -1; return; }
            if (miracle)
            {
                var m = Miracles.Of(Active.Value);
                _area.gameObject.SetActive(true);
                _area.position = _snapAt + Vector3.up * 0.35f;
                float ar = (Free ? Hand.ReachOf(m.power) : m.radius) * (1 + Mathf.Sin(Time.unscaledTime * 4f) * 0.015f);
                _area.localScale = new Vector3(ar, 1, ar);
                _areaMat.SetColor("_Color", m.color);
            }
            HasSnap = true; SnapWorld = _snapAt; SnapLabel = label;
            _hover.gameObject.SetActive(true);
            _hover.position = _snapAt + Vector3.up * 0.1f;
            float r = Active == PowerType.Drop ? 1.6f : 1.3f;
            r *= 1 + Mathf.Sin(Time.unscaledTime * 7f) * 0.06f;
            _hover.localScale = new Vector3(r, 1, r);
            _hoverMat.SetColor("_Color", miracle ? Miracles.Of(Active.Value).color : Active == PowerType.Distract ? new Color(0.85f, 0.4f, 1.3f) : Active == PowerType.Beckon ? new Color(1.5f, 0.75f, 0.55f) : new Color(1.2f, 1.1f, 1.2f));
        }
        /// <summary>Give a toy or a pebble its push, wherever the wish came from (a tap in the village or on its gold number).</summary>
        public void Push(Prop p)
        {
            if (Wasted(p)) return;
            var to = p.type == PropType.Pebble ? View.World.SuggestNudgeTarget(p.id) : p.pos;
            Session.Act(PlayerInput.Nudge(p.id, to), TerrainBuilder.Ground(to));
        }

        /// <summary>A pebble that nobody would step on is better kept for later (dragging it somewhere still works).</summary>
        bool Wasted(Prop p)
        {
            var w = View.World;
            if (!w.Mischief || p.type != PropType.Pebble || w.SomeoneFor(p.id)) return false;
            Session.Toast("Nobody is coming this way just now. Try it when somebody is near.");
            return true;
        }

        Vector3 ClampNudge(Prop p, Vector3 world)
        {
            var from = new Vector3(p.pos.x, 0, p.pos.z);
            var to = new Vector3(world.x, 0, world.z);
            var d = to - from;
            if (d.magnitude > World.NudgeRange) to = from + d.normalized * World.NudgeRange;
            return TerrainBuilder.Ground(to.x, to.z);
        }

        void PreviewNudge(Camera cam, Vector2 pos)
        {
            var p = View.World.GetProp(_dragProp);
            if (p == null || !TerrainBuilder.Raycast(cam.ScreenPointToRay(pos), out var hit)) return;
            var to = ClampNudge(p, hit);
            var from = TerrainBuilder.Ground(p.pos);
            _line.positionCount = 2;
            _line.SetPosition(0, from + Vector3.up * 0.3f);
            _line.SetPosition(1, to + Vector3.up * 0.3f);
            _ghost.gameObject.SetActive(true);
            _ghost.position = to + Vector3.up * 0.08f;
            _ghost.localScale = Vector3.one * 0.9f;
        }

        static bool Rolls(Prop p) => p.type == PropType.Pebble || p.type == PropType.GroundItem;

        /// <summary>It is under the finger, but nothing has happened yet: in a challenge a push can be one of three, or the only one.</summary>
        void PreviewShove(Vector2 pos)
        {
            var p = View.World.GetProp(_dragProp);
            if (p == null || (!_shoving && Vector2.Distance(pos, _downScreen) < Px(16))) return;
            if (!_shoving)
            {
                _shoving = true;
                OnHint?.Invoke(Rolls(p) ? "Let go, and there it stays. Back where it was: never mind." : p.type == PropType.Cart ? "Let go, and down the lane it rolls. Back where it was: never mind." : "Let go, and it comes off its hook. Back where it was: never mind.");
            }
            if (!Rolls(p)) return;
            var to = TerrainBuilder.Ground(Hand.Shove(p, pos));
            _line.positionCount = 2;
            _line.SetPosition(0, TerrainBuilder.Ground(p.pos) + Vector3.up * 0.3f);
            _line.SetPosition(1, to + Vector3.up * 0.3f);
            _ghost.gameObject.SetActive(true);
            _ghost.position = to + Vector3.up * 0.08f;
            _ghost.localScale = Vector3.one * 0.9f;
        }

        void EndShove()
        {
            if (!_shoving) return;
            _shoving = false; Hand.Unshove();
            OnHint?.Invoke(null);
        }

        void Shoved(Vector2 pos, bool back)
        {
            var p = View.World.GetProp(_dragProp);
            var to = p != null && Rolls(p) ? Hand.Shove(p, pos) : p != null ? p.pos : default;
            EndShove();
            if (p == null || back || (Rolls(p) && Vec2.Distance(to, p.pos) < 1f)) return;
            Session.Act(PlayerInput.Nudge(p.id, to), TerrainBuilder.Ground(to));
        }

        void PreviewGust(Camera cam, Vector2 pos)
        {
            if (!TerrainBuilder.Raycast(cam.ScreenPointToRay(pos), out var hit)) return;
            var dir = hit - _downWorld; dir.y = 0;
            if (dir.magnitude < 0.5f) { _line.positionCount = 0; return; }
            var a = _downWorld + Vector3.up * 2;
            var b = a + dir.normalized * 30;
            _line.positionCount = 3;
            _line.SetPosition(0, a);
            _line.SetPosition(1, Vector3.Lerp(a, b, 0.5f) + Vector3.up * 1.5f);
            _line.SetPosition(2, b);
            _ghost.gameObject.SetActive(true);
            _ghost.position = _downWorld + Vector3.up * 0.1f;
            _ghost.localScale = Vector3.one * 4;
        }

        /// <summary>One whole tap, as if a finger had done it (for automatic play-throughs).</summary>
        public void TapAt(Vector2 pos)
        {
            if (Session == null || Session.Timeline == null || !Session.AcceptsInput) return;
            OnPress?.Invoke();
            PointerAt = pos; ByTouch = true;
            if (Free && Active == null && Hand.Press(pos)) { if (Hand.LetGo()) Touched(Rig.Cam, pos, Session.DisplayTime); return; }
            if (Free && Active == PowerType.Distract) { Hand.Light(); Hand.LetGo(); return; }
            if (Free && Active.HasValue && World.IsMiracle(Active.Value)) { if (Ready(Active.Value)) { Hand.Call(Active.Value); Hand.LetGo(); } return; }
            _downScreen = pos;
            TerrainBuilder.Raycast(Rig.Cam.ScreenPointToRay(pos), out _downWorld);
            if (Active == PowerType.Nudge)
            {
                var pick = View.Pick(Rig.Cam, pos, Session.DisplayTime, true, Px(64));
                if (pick.kind == PickKind.Prop && View.World.GetProp(pick.id) is Prop p && (p.type == PropType.Pebble || p.type == PropType.GroundItem)) _dragProp = p.id;
            }
            Release(Rig.Cam, pos, true, Session.DisplayTime);
            Cancel();
        }

        void Release(Camera cam, Vector2 pos, bool tap, double t)
        {
            var w = View.World;
            if (Active == null)
            {
                if (_shoving) { Shoved(pos, tap); return; }
                if (!tap) return;
                var pick = View.Pick(cam, pos, t, false, Px(44));
                // toys and pebbles are there to be pushed: no need to pick up a power first
                if (w.Mischief && !Free && pick.kind == PickKind.Prop && w.GetProp(pick.id) is Prop toy && (World.IsToy(toy.type) || toy.type == PropType.Pebble)) { Push(toy); return; }
                OnSelect?.Invoke(pick);
                return;
            }
            switch (Active.Value)
            {
                case PowerType.Nudge:
                {
                    if (_dragProp >= 0)
                    {
                        var p = w.GetProp(_dragProp);
                        if (p == null) return;
                        if (tap)
                        {
                            // one tap is enough: roll it onto the path of whoever is coming (or the nearest road)
                            if (Wasted(p)) return;
                            var s = w.SuggestNudgeTarget(p.id);
                            var at = TerrainBuilder.Ground(s.x, s.z);
                            Session.Act(PlayerInput.Nudge(p.id, s), at);
                            return;
                        }
                        if (!TerrainBuilder.Raycast(cam.ScreenPointToRay(pos), out var hit)) return;
                        var to = ClampNudge(p, hit);
                        Session.Act(PlayerInput.Nudge(p.id, new Vec2(to.x, to.z)), to);
                        return;
                    }
                    var pick = View.Pick(cam, pos, t, true, Px(64));
                    if (pick.kind == PickKind.Prop)
                    {
                        var p = w.GetProp(pick.id);
                        if (p != null && (p.type == PropType.Lantern || p.type == PropType.Cart || World.IsToy(p.type)))
                        { Session.Act(PlayerInput.Nudge(p.id, p.pos), TerrainBuilder.Ground(p.pos)); return; }
                    }
                    if (tap) OnHint?.Invoke("Nudge works on anything ringed: the toys, pebbles, trinkets, the lantern, the hay cart."); // a drag was a camera pan
                    return;
                }
                case PowerType.Gust:
                {
                    if (!TerrainBuilder.Raycast(cam.ScreenPointToRay(pos), out var hit)) return;
                    var dir = hit - _downWorld; dir.y = 0;
                    if (dir.magnitude < 1.5f) { OnHint?.Invoke(Free ? FingerHint(PowerType.Gust) : "Drag to show which way the wind should blow."); return; }
                    Vec2 origin = new Vec2(_downWorld.x, _downWorld.z), way = new Vec2(dir.x, dir.z);
                    bool free = Free;
                    var gust = PlayerInput.GustAt(origin, way);
                    if (free) gust.amount = 1;       // what it takes along is seen rolling
                    var wind = Session.Act(gust, _downWorld);
                    if (free && wind.ok && wind.eventId >= 0) Hand.Blow(origin, way.Normalized, wind.eventId);
                    return;
                }
                case PowerType.Distract:
                {
                    if (!tap) return; // a drag is a camera move, not a choice
                    if (!SnapTarget(cam, pos, out var cid, out var cat, out _)) { OnHint?.Invoke("Tap near a villager who is outdoors (ringed targets)."); return; }
                    Session.Act(PlayerInput.DistractCitizen(cid), cat);
                    return;
                }
                case PowerType.Beckon:
                {
                    if (!tap) return;
                    if (!SnapTarget(cam, pos, out var bid, out var bat, out _))
                    {
                        OnHint?.Invoke(_beckonFirst < 0 ? "Tap a villager who is outdoors." : "Tap someone outdoors within a short walk of them.");
                        return;
                    }
                    if (_beckonFirst < 0)
                    {
                        _beckonFirst = bid;
                        OnHint?.Invoke($"Now tap who {w.GetCitizen(bid).firstName} should go and talk to.");
                        return;
                    }
                    int first = _beckonFirst;
                    _beckonFirst = -1;
                    _ghost.gameObject.SetActive(false);
                    Session.Act(PlayerInput.BeckonTo(first, bid), bat);
                    return;
                }
                case PowerType.Drop:
                {
                    if (!tap || !SnapTarget(cam, pos, out int under, out var hit, out _)) return;
                    var spot = new Vec2(hit.x, hit.z);
                    var drop = under >= 0 && w.Mischief ? PlayerInput.DropOn(under, spot) : PlayerInput.DropAt(spot);
                    if (Free) drop.amount = 1;       // it is there already, and only has to let go
                    Session.Act(drop, hit);
                    return;
                }
                default:
                {
                    if (!tap || !World.IsMiracle(Active.Value) || !SnapTarget(cam, pos, out _, out var where, out _)) return;
                    Session.Act(PlayerInput.Miracle(Active.Value, new Vec2(where.x, where.z)), where);
                    return;
                }
            }
        }
    }
}
