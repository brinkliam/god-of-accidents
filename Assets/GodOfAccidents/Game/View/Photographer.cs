using System.Collections.Generic;
using GOA.Sim;
using UnityEngine;

namespace GOA.Game
{
    /// <summary>
    /// Takes the pictures for the front page: one extra look at the village, through a small camera of its own, at the moment
    /// when the most people were off their feet (or at least running from a bedsheet) at once. Every act of the player's has a picture of its own, so that the
    /// paper can print the one that belongs to its headline.
    /// </summary>
    public sealed class Photographer
    {
        const int W = 640, H = 400, Most = 4;
        const float Range = 45f, Apart = 0.9f;

        sealed class Shot { public RenderTexture print; public int act = -1, worth; public long time; public bool taken; }

        Camera _cam;
        RenderTexture _raw;
        Material _ink;
        Vector3 _at;
        float _due = -1, _next, _far, _yaw, _pitch;
        bool _open;
        Shot _for;
        Shot[] _today = Film(), _yesterday = Film();

        static Shot[] Film() { var f = new Shot[Most]; for (int i = 0; i < Most; i++) f[i] = new Shot(); return f; }

        /// <summary>Yesterday's picture of what came of this act; null when nobody took one. Also when it was taken.</summary>
        public RenderTexture Of(int act, out long time)
        {
            foreach (var s in _yesterday) if (s.taken && s.act == act) { time = s.time; return s.print; }
            time = 0;
            return null;
        }

        /// <summary>Something went wrong for somebody: is it the best picture yet of what the player has set off?</summary>
        public void Consider(World w, SimEvent e, CameraRig rig)
        {
            bool fall = ScoreKeeper.IsFall(e);
            if (!e.hasPos || !(fall || e.type == SimEventType.Panic) || rig == null || rig.Distance > 130) return;    // falls, and people running from bees or bedsheets
            var at = TerrainBuilder.Ground(e.pos);
            if (Vector3.Distance(rig.Target, at) > Range) return;       // what the player isn't looking at isn't drawn
            var down = new List<Vector3>(); var mid = Vector3.zero;
            foreach (var c in w.Citizens)
            {
                if (!c.IsActive || System.Array.IndexOf(e.actors, c.id) < 0 && !w.IsDown(c)) continue;
                var p = w.PositionNow(c);
                if (Vec2.Distance(p, e.pos) > 8) continue;
                var g = TerrainBuilder.Ground(p);
                down.Add(g); mid += g;
            }
            if (down.Count == 0) return;
            int worth = down.Count * (fall ? 10 : 4) + (e.look == Look.Fly || e.look == Look.Butt || e.look == Look.Bonk || e.look == Look.Bowled || e.look == Look.Splat ? 4 : 0);
            int act = e.roots[e.roots.Length - 1];
            if (_due >= 0 && _for.act != act || Time.unscaledTime < _next) return;   // it is busy with something else

            // the film for this act, or an empty one, or the one that would be missed least
            Shot film = null;
            foreach (var s in _today) if (s.act == act) { film = s; break; }
            if (film == null) foreach (var s in _today) if (film == null || s.worth < film.worth) film = s;
            if (worth <= film.worth) return;
            if (film.act != act) { film.act = act; film.taken = false; }
            film.worth = worth; film.time = e.time;
            _for = film;

            mid /= down.Count;
            _at = Vector3.Lerp(at, mid, 0.6f);
            float wide = 0;
            foreach (var g in down) wide = Mathf.Max(wide, Vector3.Distance(g, _at));
            _far = Mathf.Lerp(9.5f, 14.5f, Mathf.InverseLerp(1.5f, 7f, wide));
            (_yaw, _pitch) = rig.Clearest(_at, _far, rig.Yaw, 27f);     // from the height of somebody on a doorstep: faces, not hats
            if (_due < 0) _due = Time.unscaledTime + 0.3f;              // halfway down is funnier than still standing
        }

        public void Tick(Camera eye)
        {
            if (_open)
            {
                // it looked at the village during the last frame: print what it saw
                _open = false; _cam.enabled = false;
                if (_ink != null) Graphics.Blit(_raw, _for.print, _ink); else Graphics.Blit(_raw, _for.print);
                _for.taken = true;
                return;
            }
            if (_due < 0 || Time.unscaledTime < _due || eye == null) return;
            _due = -1; _next = Time.unscaledTime + Apart;
            Prepare();
            _cam.CopyFrom(eye);
            _cam.targetTexture = _raw;
            _cam.rect = new Rect(0, 0, 1, 1);
            _cam.aspect = W / (float)H;
            _cam.fieldOfView = 34;
            _cam.cullingMask &= ~(1 << Fx.Signs);
            var look = Quaternion.Euler(_pitch, _yaw, 0);
            _cam.transform.SetPositionAndRotation(_at + Vector3.up * 0.8f - look * Vector3.forward * _far, look);
            _cam.enabled = _open = true;
        }

        void Prepare()
        {
            if (_cam == null)
            {
                _cam = new GameObject("Photographer").AddComponent<Camera>();
                _cam.enabled = false;
                var shader = Resources.Load<Shader>("Shaders/GOA_Newsprint");
                if (shader != null && shader.isSupported) _ink = new Material(shader);
            }
            if (_raw == null)
            {
                _raw = Paper(24, "Photo");
                _raw.useMipMap = true; _raw.autoGenerateMips = true;    // the smallest one tells the printer how bright it was
            }
            if (_for.print == null) _for.print = Paper(0, "Print");
        }

        static RenderTexture Paper(int depth, string name) =>
            new RenderTexture(W, H, depth, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = name, filterMode = FilterMode.Bilinear };

        /// <summary>A new day: the pictures taken so far go to print.</summary>
        public void Turn()
        {
            Stop();
            (_today, _yesterday) = (_yesterday, _today);
            Wipe(_today);
        }

        public void Clear() { Stop(); Wipe(_today); Wipe(_yesterday); }

        void Stop() { _due = -1; if (_open) { _open = false; _cam.enabled = false; } }

        static void Wipe(Shot[] film) { foreach (var s in film) { s.act = -1; s.worth = 0; s.taken = false; } }
    }
}
