using GOA.Sim;
using UnityEngine;

namespace GOA.Game
{
    /// <summary>
    /// A light at the tip of the finger. Whoever sees it stops, and goes after it for as long as the finger is down: out of a
    /// lane, onto a wet patch, in front of a barrel. Let it go out beside somebody else, and the two of them get talking.
    /// </summary>
    public sealed partial class Hand
    {
        int _lit = -1;                 // who comes after the light (-1: nobody has seen it yet)
        Vector3 _ledTo; float _leadNext, _litSince;
        int _guest = -1, _host = -1;   // the light has gone out beside somebody: who still has to get there, and to whom
        float _guestUntil;
        ParticleSystem _mote;

        /// <summary>The light has been chosen, and the finger comes down (called by PowerController).</summary>
        public void Light()
        {
            if (!On || _roller == null) return;
            _from = Powers.PointerAt; _since = Time.unscaledTime; _above = 0; _trail.Clear();
            _grip = Grip.Light; _lit = -1; _guest = _host = -1; _prop = null; _held = null;
            Point();
            Catch();
        }

        Citizen Lit => _lit >= 0 ? _world.GetCitizen(_lit) : null;

        /// <summary>Somebody near the light looks up.</summary>
        void Catch()
        {
            var w = _world;
            if (!View.SnapCitizen(Rig.Cam, Lifted(Powers.PointerAt), Powers.Reach(78), c => w.IsAwakeOutside(c) && !w.IsDown(c) && c.activity.kind != ActivityKind.Distracted, out int id, out var at)) return;
            var r = Session.Act(PlayerInput.DistractCitizen(id), at);
            if (!r.ok || r.eventId < 0) { _grip = Grip.None; return; }
            _lit = id; _ledTo = at; _leadNext = Time.unscaledTime + 0.3f; _litSince = Time.unscaledTime;
            Session.Took(null);
            Kinds |= LightUsed;
        }
        const int LightUsed = 1 << 30;

        /// <summary>The place on the screen that a finger means, when what it carries is held a little above it.</summary>
        Vector2 Lifted(Vector2 pos) => new Vector2(pos.x, pos.y + Powers.Reach(_above));

        /// <summary>Where the light goes, they go.</summary>
        void LeadOn()
        {
            if (_lit < 0) { Catch(); return; }
            var c = Lit;
            if (c == null || !_world.CanLead(c)) { if (Time.unscaledTime - _litSince > 0.5f) { _grip = Grip.None; _lit = -1; } return; }
            if (Time.unscaledTime < _leadNext || Flat(_goal - _ledTo) < 1.1f) return;
            _leadNext = Time.unscaledTime + 0.45f;
            SendTo(c, _goal);
        }

        void SendTo(Citizen c, Vector3 to)
        {
            var from = _world.PositionNow(c);
            var way = V(to) - from;
            // a light too far off is out of their sight: it is held where they still see it
            if (way.Length > World.LeadReach - 1) to = TerrainBuilder.Ground(from + way.Normalized * (World.LeadReach - 1));
            if (Session.Handle(PlayerInput.Hand(HandStep.Lead, c.id, V(to))).ok) _ledTo = to;
        }

        /// <summary>Who stands where the light goes out.</summary>
        CitizenView Beside(Vector3 at, float reach)
        {
            CitizenView best = null;
            foreach (var v in View.InSight)
            {
                if (v.citizenId == _lit || v.Down) continue;
                float d = Flat(v.transform.position - at);
                if (d < reach) { reach = d; best = v; }
            }
            return best;
        }

        void LightOut()
        {
            var c = Lit;
            if (c != null && Beside(_goal, 3f) is CitizenView o)
            {
                _guest = _lit; _host = o.citizenId; _guestUntil = Time.unscaledTime + 16; _leadNext = 0;
            }
            _lit = -1;
        }

        /// <summary>They have been shown where to go. Once they are there, the two of them stop and talk.</summary>
        void Introduce()
        {
            if (_guest < 0) return;
            Citizen a = _world.GetCitizen(_guest), b = _world.GetCitizen(_host);
            if (a == null || b == null || Time.unscaledTime > _guestUntil || !_world.CanLead(a) || !_world.IsAwakeOutside(b)) { _guest = _host = -1; return; }
            var to = _world.PositionNow(b);
            if (Vec2.Distance(_world.PositionNow(a), to) < 4f)
            {
                Session.Handle(PlayerInput.Hand(HandStep.Bring, a.id, to, default, b.id));
                _guest = _host = -1;
                return;
            }
            if (Time.unscaledTime < _leadNext) return;
            _leadNext = Time.unscaledTime + 0.6f;
            if (Flat(TerrainBuilder.Ground(to) - _ledTo) > 1.2f) SendTo(a, TerrainBuilder.Ground(to));
        }

        /// <summary>The light itself. Once somebody follows it, it is the glimmer that the village knows of, held by the finger.</summary>
        void Mote()
        {
            bool alone = _grip == Grip.Light && _lit < 0;
            if (alone && _mote == null) { _mote = Fx.Make(transform, "Mote", Fx.GlimmerCfg); Fx.SetRate(_mote, 0); }
            if (_mote != null)
            {
                Fx.SetRate(_mote, alone ? Fx.GlimmerCfg.rate : 0);
                if (alone) _mote.transform.position = _goal + Vector3.up * 1.9f;
            }
            View.LightHeld = _grip == Grip.Light && _lit >= 0 ? (_lit, _goal + Vector3.up * 1.9f) : ((int, Vector3)?)null;
            if (_grip != Grip.Light || _lit < 0) return;
            string name = Lit?.firstName ?? "";
            var o = Beside(_goal, 3f);
            Caption = o != null ? $"Let go: {name} meets {_world.GetCitizen(o.citizenId)?.firstName}" : $"{name} follows the light";
            CaptionAt = _goal + Vector3.up * 3.4f; CaptionBest = false; CaptionSmall = true;
            _captionUntil = Time.unscaledTime + 0.15f;
        }
    }
}
