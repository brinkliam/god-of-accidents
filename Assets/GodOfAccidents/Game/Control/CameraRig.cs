using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GOA.Game
{
    /// <summary>
    /// The god's-eye camera: orbit, pan and zoom from a whole-valley vista down to a single villager, with smooth
    /// cinematic moves to events. Works with mouse + keyboard and with touch (pinch, twist, drag).
    /// </summary>
    public sealed class CameraRig : MonoBehaviour
    {
        public Camera Cam { get; private set; }
        public Vector3 Target = new Vector3(8, 0, -6);
        public float Yaw = 205, Pitch = 48, Distance = 95;
        float _yawS, _pitchS, _distS;
        Vector3 _targetS;
        public float MinDistance = 7, MaxDistance = 340;
        public Func<Vector2, bool> IsOverUI = _ => false;
        public Func<bool> GestureCaptured = () => false;   // a power is using the pointer
        public bool InputEnabled = true;
        public bool AutoOrbit;                             // main-menu vista
        public Func<Vector3> Follow;
        /// <summary>Lowest height the camera may sit at this spot (roofs, towers). Supplied by the world view.</summary>
        public Func<Vector3, float> CameraFloor = _ => float.MinValue;
        /// <summary>How high whatever stands on this spot reaches (a roof, a tower). Supplied by the world view.</summary>
        public Func<Vector3, float> RoofAt = _ => float.MinValue;
        /// <summary>The same for trees: see <see cref="Foliage.CrownAt"/>.</summary>
        public Func<Vector3, float> TreeAt = _ => float.MinValue;
        /// <summary>True while time is paused: the camera holds still unless the player moves it.</summary>
        public bool Frozen;
        float _shake, _shakeAmp;
        float _cineT = -1, _cineDur;
        Vector3 _cineFromT, _cineToT;
        float _cineFromD, _cineToD, _cineFromYaw, _cineToYaw, _cineFromPitch, _cineToPitch;
        Vector2 _lastMouse;
        bool _panning, _orbiting;
        float _lastPinch = -1, _lastTwist;
        Vector2 _lastTouchCenter;
        public bool UserMovedRecently => Time.unscaledTime - _lastUserInput < 1.5f;
        float _lastUserInput = -10;

        public void Init()
        {
            var go = new GameObject("Main Camera");
            go.tag = "MainCamera";
            go.transform.SetParent(transform, false);
            Cam = go.AddComponent<Camera>();
            Cam.nearClipPlane = 0.3f;
            Cam.farClipPlane = 2200;
            Cam.fieldOfView = 38;
            Cam.clearFlags = CameraClearFlags.Skybox;
            go.AddComponent<AudioListener>();
            _yawS = Yaw; _pitchS = Pitch; _distS = Distance; _targetS = Target;
        }

        bool _blind; int _sees;

        /// <summary>Nothing behind a page that fills the screen needs drawing.</summary>
        public bool Blind
        {
            get => _blind;
            set
            {
                if (_blind == value) return;
                _blind = value;
                if (value) { _sees = Cam.cullingMask; Cam.cullingMask = 0; Cam.clearFlags = CameraClearFlags.SolidColor; Cam.backgroundColor = new Color(0.01f, 0.007f, 0.016f); }
                else { Cam.cullingMask = _sees; Cam.clearFlags = CameraClearFlags.Skybox; }
            }
        }

        /// <summary>
        /// Go and look at something. Without a direction of its own the camera keeps the one it has, or takes the nearest one
        /// from which no house stands in the way.
        /// </summary>
        public void FocusOn(Vector3 point, float distance, float duration = 1.6f, float? yaw = null, float? pitch = null)
        {
            Follow = null;
            _cineT = 0; _cineDur = Mathf.Max(0.05f, duration);
            _cineFromT = Target; _cineToT = point;
            _cineFromD = Distance; _cineToD = Mathf.Clamp(distance, MinDistance, MaxDistance);
            _cineFromYaw = Yaw; _cineToYaw = yaw ?? Yaw;
            _cineFromPitch = Pitch; _cineToPitch = pitch ?? Mathf.Lerp(34, 62, Mathf.InverseLerp(MinDistance, 200, distance));
            if (!yaw.HasValue && distance < 75) (_cineToYaw, _cineToPitch) = Clearest(point, _cineToD, _cineToYaw, _cineToPitch);
        }

        /// <summary>
        /// What to look at so that this spot is seen higher in the picture than its middle, by a part of the picture's height:
        /// for when a card covers the bottom.
        /// </summary>
        public Vector3 Above(Vector3 at, float distance, float yaw, float pitch, float up)
        {
            float back = up * 2f * distance * Mathf.Tan(Cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Sin(Mathf.Max(20f, pitch) * Mathf.Deg2Rad);
            return at - Quaternion.Euler(0, yaw, 0) * Vector3.forward * back;
        }

        /// <summary>Somebody else steers for a while (see ActionCam): drop any move of our own.</summary>
        public void TakeOver() { Follow = null; _cineT = -1; }

        /// <summary>True when the player has moved the camera since this moment (unscaled time).</summary>
        public bool MovedSince(float when) => _lastUserInput > when;

        // ------------------------------------------------------------------ seeing past the houses

        static readonly float[] Turns = { 0, 18, -18, 36, -36, 60, -60, 85, -85, 115, -115, 150, -150, 180 };

        /// <summary>
        /// The direction nearest to this one (or a steeper one) from which nothing stands before what we look at, and from which
        /// we see a village and not a roof.
        /// </summary>
        public (float yaw, float pitch) Clearest(Vector3 at, float distance, float yaw, float pitch)
        {
            float best = float.MaxValue, y = yaw, p = pitch;
            foreach (float turn in Turns)
                for (int k = 0; k < 3; k++)
                {
                    float steep = Mathf.Min(74, pitch + k * 9);
                    float cost = Mathf.Abs(turn) / 40f + k * 0.4f;
                    if (cost >= best) continue;
                    cost += Hidden(at, distance, yaw + turn, steep) * 12;
                    if (cost >= best) continue;
                    cost += Roofs(at, distance, yaw + turn, steep) * 5;
                    if (cost < best - 0.001f) { best = cost; y = yaw + turn; p = steep; }
                }
            return (y, p);
        }

        /// <summary>How much of the picture would be roofs, 0..1. One looks at fifteen spots of it, more of them near the bottom.</summary>
        public float Roofs(Vector3 at, float distance, float yaw, float pitch)
        {
            var rot = Quaternion.Euler(pitch, yaw, 0);
            var eye = at - rot * Vector3.forward * distance;
            float up = Mathf.Tan(Cam.fieldOfView * 0.5f * Mathf.Deg2Rad), across = up * Cam.aspect;
            int roofs = 0;
            for (int row = 0; row < 5; row++)
                for (int col = -1; col <= 1; col++)
                {
                    var dir = rot * new Vector3(col * 0.62f * across, (row * 0.36f - 0.86f) * up, 1);
                    if (dir.y > -0.05f) continue;
                    // from where the look comes down among the roofs to where it meets the ground
                    float d = Mathf.Max(0, (at.y + 16 - eye.y) / dir.y), end = (at.y + 0.5f - eye.y) / dir.y;
                    for (; d < end; d += 2.2f)
                    {
                        var p = eye + dir * d;
                        if (p.y < RoofAt(p)) { roofs++; break; }
                    }
                }
            return roofs / 15f;
        }

        /// <summary>How much of the way from here to the camera runs through buildings and trees, 0..1: straight, and a few steps to either side.</summary>
        public float Hidden(Vector3 at, float distance, float yaw, float pitch)
        {
            var rot = Quaternion.Euler(pitch, yaw, 0);
            Vector3 back = rot * Vector3.back, side = rot * Vector3.right;
            float hidden = 0;
            for (int s = -1; s <= 1; s++)
            {
                var from = at + Vector3.up + side * (s * 3.5f);
                if (s == 0) from.y = Mathf.Max(from.y, RoofAt(from));     // what happens in a house is seen by its roof
                float weight = s == 0 ? 0.6f : 0.2f;
                for (float d = 1.5f; d < distance; d += 2f)
                {
                    var p = from + back * d;
                    if (p.y > at.y + 26) break;
                    if (p.y < RoofAt(p) || p.y < TreeAt(p)) { hidden += weight; break; }
                }
            }
            return hidden;
        }

        /// <summary>The player can see this place well as it is: near enough, away from the edges, and with no house before it.</summary>
        public bool Sees(Vector3 at)
        {
            if (Distance > 72) return false;
            var p = Cam.WorldToViewportPoint(at + Vector3.up);
            return p.z > 0 && p.x > 0.1f && p.x < 0.9f && p.y > 0.26f && p.y < 0.88f && Hidden(at, Distance, Yaw, Pitch) < 0.5f;
        }

        void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (InputEnabled && !AutoOrbit) HandleInput(dt);
            if (AutoOrbit && !Frozen) Yaw += dt * 2.2f;

            if (_cineT >= 0)
            {
                _cineT += dt;
                float u = Mathf.Clamp01(_cineT / _cineDur);
                float e = u * u * (3 - 2 * u);
                Target = Vector3.Lerp(_cineFromT, _cineToT, e);
                // arc the zoom: pull out a little mid-flight for a sense of travel
                float arc = Mathf.Sin(u * Mathf.PI) * Mathf.Min(60, Vector3.Distance(_cineFromT, _cineToT) * 0.35f);
                Distance = Mathf.Lerp(_cineFromD, _cineToD, e) + arc;
                Yaw = Mathf.LerpAngle(_cineFromYaw, _cineToYaw, e);
                Pitch = Mathf.Lerp(_cineFromPitch, _cineToPitch, e);
                if (u >= 1) _cineT = -1;
            }
            else if (Follow != null && !Frozen)
            {
                Target = Vector3.Lerp(Target, Follow(), 1 - Mathf.Exp(-dt * 4));
            }

            Target.x = Mathf.Clamp(Target.x, -205, 205);
            Target.z = Mathf.Clamp(Target.z, -205, 205);
            Target.y = Mathf.Max(TerrainBuilder.WaterLevel, TerrainBuilder.Height(Target.x, Target.z));
            Distance = Mathf.Clamp(Distance, MinDistance, MaxDistance);
            // pitch eases toward top-down as you zoom out, like peering into a diorama
            float minPitch = Mathf.Lerp(16, 34, Mathf.InverseLerp(30, MaxDistance, Distance));
            Pitch = Mathf.Clamp(Pitch, minPitch, 82);

            float k = 1 - Mathf.Exp(-dt * 9);
            _yawS = Mathf.LerpAngle(_yawS, Yaw, k);
            _pitchS = Mathf.Lerp(_pitchS, Pitch, k);
            _distS = Mathf.Lerp(_distS, Distance, k);
            _targetS = Vector3.Lerp(_targetS, Target, k);

            var rot = Quaternion.Euler(_pitchS, _yawS, 0);
            var pos = _targetS - rot * Vector3.forward * _distS;
            float ground = TerrainBuilder.Height(pos.x, pos.z) + 2.5f;
            if (pos.y < ground) pos.y = ground;
            // never end up inside a roof: lift over buildings, easing so close-ups glide over the eaves
            float floor = CameraFloor(pos);
            if (pos.y < floor) pos.y = floor;
            var look = Quaternion.LookRotation(_targetS - pos);
            if (_shake > 0)
            {
                _shake -= dt;
                float a = _shakeAmp * Mathf.Clamp01(_shake * 3f) * Mathf.Min(1.5f, _distS / 40f);
                pos += new Vector3(Mathf.PerlinNoise(Time.unscaledTime * 23f, 0.1f) - 0.5f, Mathf.PerlinNoise(0.7f, Time.unscaledTime * 21f) - 0.5f, 0) * a;
            }
            Cam.transform.SetPositionAndRotation(pos, look);

        }

        void UserInput() { _lastUserInput = Time.unscaledTime; _cineT = -1; }

        /// <summary>The village moves along under a finger that has something in it. It feels like the player's own doing, but it isn't their choice of a view.</summary>
        public void Carry(Vector3 metres) { Follow = null; _cineT = -1; Target += metres; _targetS += metres * 0.35f; }

        /// <summary>A short camera jolt, scaled by how far out the camera is.</summary>
        public void Shake(float amplitude, float seconds) { if (GameSettings.ReduceMotion) return; _shakeAmp = Mathf.Max(_shakeAmp * (_shake > 0 ? 1 : 0), amplitude); _shake = Mathf.Max(_shake, seconds); }

        void HandleInput(float dt)
        {
            var mouse = Mouse.current;
            var kb = Keyboard.current;
            var touch = Touchscreen.current;
            bool touching = touch != null && touch.touches.Count > 0 && CountTouches(touch) > 0;

            if (kb != null)
            {
                Vector2 move = Vector2.zero;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) move.y += 1;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) move.y -= 1;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) move.x -= 1;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) move.x += 1;
                if (move != Vector2.zero) { Pan(move * dt * Distance * 0.9f); Follow = null; UserInput(); }
                if (kb.qKey.isPressed) { Yaw -= dt * 70; UserInput(); }
                if (kb.eKey.isPressed) { Yaw += dt * 70; UserInput(); }
                if (kb.rKey.isPressed) { Distance *= 1 - dt * 1.4f; UserInput(); }
                if (kb.fKey.isPressed) { Distance *= 1 + dt * 1.4f; UserInput(); }
            }

            if (!touching && mouse != null)
            {
                var mp = mouse.position.ReadValue();
                bool overUI = IsOverUI(mp);
                float scroll = mouse.scroll.ReadValue().y;
                if (!overUI && Mathf.Abs(scroll) > 0.01f)
                {
                    float factor = Mathf.Pow(0.9f, Mathf.Sign(scroll) * Mathf.Min(3, Mathf.Abs(scroll) / 60f + 0.5f));
                    ZoomToward(mp, factor);
                    UserInput();
                }
                if (mouse.rightButton.wasPressedThisFrame || mouse.middleButton.wasPressedThisFrame) { _orbiting = !overUI; _lastMouse = mp; }
                if (mouse.leftButton.wasPressedThisFrame) { _panning = !overUI && !GestureCaptured(); _lastMouse = mp; _drag = Vector2.zero; }
                if (!mouse.rightButton.isPressed && !mouse.middleButton.isPressed) _orbiting = false;
                if (!mouse.leftButton.isPressed || GestureCaptured()) _panning = false;
                var delta = mp - _lastMouse;
                _lastMouse = mp;
                if (_orbiting && delta.sqrMagnitude > 0) { Yaw += delta.x * 0.25f; Pitch -= delta.y * 0.2f; UserInput(); }
                if (_panning) Drag(delta);
            }

            if (touching) HandleTouch(touch);
            else _lastPinch = -1;
        }

        static int CountTouches(Touchscreen ts)
        {
            int n = 0;
            foreach (var t in ts.touches) if (t.press.isPressed) n++;
            return n;
        }

        void HandleTouch(Touchscreen ts)
        {
            Vector2 a = default, b = default; int n = 0;
            foreach (var t in ts.touches)
            {
                if (!t.press.isPressed) continue;
                if (n == 0) a = t.position.ReadValue(); else if (n == 1) b = t.position.ReadValue();
                n++;
            }
            if (n >= 2)
            {
                float pinch = Vector2.Distance(a, b);
                float twist = Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg;
                var center = (a + b) * 0.5f;
                if (_lastPinch > 0)
                {
                    ZoomToward(center, _lastPinch / Mathf.Max(1, pinch));
                    Yaw -= Mathf.DeltaAngle(_lastTwist, twist);
                    var cd = center - _lastTouchCenter;
                    Pitch -= cd.y * 0.15f;
                    UserInput();
                }
                _lastPinch = pinch; _lastTwist = twist; _lastTouchCenter = center;
            }
            else
            {
                _lastPinch = -1;
                foreach (var t in ts.touches)
                {
                    if (!t.press.isPressed) continue;
                    if (t.press.wasPressedThisFrame) _drag = Vector2.zero;
                    if (!GestureCaptured() && !IsOverUI(t.position.ReadValue())) Drag(t.delta.ReadValue());
                    break;
                }
            }
        }

        Vector2 _drag;

        /// <summary>A drag moves the map. A tap with an unsteady finger doesn't: it has to go a little way first.</summary>
        void Drag(Vector2 by)
        {
            if (by.sqrMagnitude < 0.01f) return;
            float before = _drag.magnitude, slack = Frame.Height * 0.012f;
            _drag += by;
            if (before < slack && _drag.magnitude < slack) return;
            if (before < slack) _drag = _drag.normalized * (slack + 1);   // from here on it counts, even when it turns back
            PanScreen(by); Follow = null; UserInput();
        }

        void Pan(Vector2 v)
        {
            var fwd = Quaternion.Euler(0, Yaw, 0) * Vector3.forward;
            var right = Quaternion.Euler(0, Yaw, 0) * Vector3.right;
            Target += right * v.x + fwd * v.y;
        }

        void PanScreen(Vector2 deltaPx)
        {
            float worldPerPx = 2f * Distance * Mathf.Tan(Cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Screen.height;
            Pan(-deltaPx * worldPerPx * 1.05f);
        }

        void ZoomToward(Vector2 screen, float factor)
        {
            float before = Distance;
            Distance = Mathf.Clamp(Distance * factor, MinDistance, MaxDistance);
            if (TerrainBuilder.Raycast(Cam.ScreenPointToRay(screen), out var hit))
            {
                float moved = 1 - Distance / before;
                Target = Vector3.Lerp(Target, hit, moved * 0.85f);
            }
        }
    }
}
