using GOA.Sim;
using UnityEngine;

namespace GOA.Game
{
    /// <summary>
    /// Miracles under the finger. The rain of frogs, the silver, the dance and the stampede begin as soon as the finger is
    /// down, and go wherever it goes for as long as they last (World.Called.cs). The star hangs over it, and the ground
    /// grumbles under it, until it lets go.
    /// </summary>
    public sealed partial class Hand
    {
        PowerType _called;
        int _act = -1;                    // the miracle that is going on under the finger (-1: not yet)
        float _callLeft, _callNext, _callSound;
        Vector3 _calledTo;
        Transform _farRing; Material _farMat; float _farShown;

        /// <summary>For how many seconds it can be led about.</summary>
        static float CallFor(PowerType p) => p == PowerType.Stampede ? 12f : 7.5f;

        /// <summary>How far around the finger it does something, in a village where it is worked by hand.</summary>
        public static float ReachOf(PowerType p) => p switch
        {
            PowerType.FrogRain => World.RainReach, PowerType.CoinShower => World.SilverReach, PowerType.DanceFever => World.DanceReach, PowerType.Stampede => World.HerdReach, _ => Miracles.Of(p).radius,
        };

        /// <summary>A miracle has been chosen, and the finger comes down (called by PowerController).</summary>
        public void Call(PowerType p)
        {
            if (!On || _roller == null) return;
            _from = Powers.PointerAt; _since = Time.unscaledTime; _above = 0; _trail.Clear();
            _grip = Grip.Called; _called = p; _act = -1; _callLeft = CallFor(p); _callSound = _callNext = 0; _prop = null; _held = null;
            Point();
        }

        void CallOn(float dt)
        {
            float now = Time.unscaledTime;
            if (now - _since < 0.12f) return;       // (a second finger within a blink means the camera)
            if (!World.CanBeLed(_called)) { Loom(dt, now); return; }
            if (_act < 0) { Begin(); return; }
            _callLeft -= dt;
            if (_callLeft <= 0) { CallEnds(); return; }
            // on to where the finger is; and whoever has come near in the meantime gets it, too
            if (now >= _callNext && (Flat(_goal - _calledTo) > 1.2f || now >= _callNext + 0.5f) && !LeadTo(false)) { _act = -1; _grip = Grip.None; return; }
            Note(Doing(_called, _world.Reached(_act)));
            if (_called == PowerType.Stampede)
            {
                double t = Session.DisplayTime;
                foreach (var r in _world.Runners)
                    if (!r.done && Random.value < dt * 2.4f && _world.ComesFrom(r.causeEventId, _act)) View.Dust(TerrainBuilder.Ground(_world.RunnerPosition(r, t)), 1);
                Rig.Shake(0.1f, 0.1f);
            }
            if (now < _callSound || !Audio) return;
            _callSound = now + (_called == PowerType.CoinShower ? 1.5f : 0.8f);
            string sound = _called switch { PowerType.FrogRain => "ribbit" + Random.Range(0, 2), PowerType.CoinShower => "coins", PowerType.Stampede => Random.value < 0.6f ? "baa" : "oink", _ => null };
            if (sound != null) Audio.At(sound, _goal, 0.45f, 0.15f);
        }

        /// <summary>It begins where the finger is.</summary>
        void Begin()
        {
            bool led = World.CanBeLed(_called);
            var input = PlayerInput.Miracle(_called, V(_goal), led);
            if (_called == PowerType.Stampede)
            {
                // the herd comes in from the side of the picture that is nearer to its pasture
                var side = Rig.Cam.transform.right; side.y = 0; side.Normalize();
                if (Vector3.Dot(side, new Vector3(VillageLayout.Pasture.center.x, 0, VillageLayout.Pasture.center.z) - _goal) < 0) side = -side;
                input.dx = side.x; input.dz = side.z;
            }
            var r = Session.Act(input, _goal);
            // (or it was only to be foreseen, and nothing has happened)
            if (!r.ok || !(_world.Ledger.Get(r.eventId) is SimEvent e) || !e.IsIntervention || e.power != _called) { _act = -1; _grip = Grip.None; return; }
            Session.Took(null);
            if (_called == PowerType.Tremor) Jolt(_goal, 20f, r.eventId);
            if (!led) return;
            _act = r.eventId; _calledTo = _goal; _callNext = Time.unscaledTime + 0.4f;
        }

        bool LeadTo(bool last)
        {
            _calledTo = _goal; _callNext = Time.unscaledTime + 0.4f;
            return Session.Handle(PlayerInput.Hand(HandStep.Steer, _act, V(_goal), V(Flick()), last ? 1 : -1)).ok;
        }

        /// <summary>The finger is lifted, or it has gone on for long enough.</summary>
        void CallEnds()
        {
            if (_act < 0) Begin();                // a star falls when it is let go; and after only a tap it still happens
            if (_act >= 0)
            {
                int n = _world.Reached(_act);
                LeadTo(true);
                if (n > 2) Say(Doing(_called, n) + "!", _goal + Vector3.up * 1.8f, false, 2.2f);
            }
            _act = -1;
            if (_grip == Grip.Called) _grip = Grip.None;
        }

        static string Doing(PowerType p, int n) => p switch
        {
            PowerType.FrogRain => n == 0 ? "Lead the rain over people" : $"{n} caught in the rain",
            PowerType.CoinShower => n == 0 ? "Lead the silver past people" : $"{n} after the silver",
            PowerType.DanceFever => n == 0 ? "Lead the music past people" : $"{n} dancing after you",
            _ => n == 0 ? "Here they come" : $"{n} run over",
        };

        /// <summary>The star hangs there and people look up; the ground grumbles, more and more.</summary>
        void Loom(float dt, float now)
        {
            float reach = Miracles.Of(_called).radius; int n = 0;
            bool star = _called == PowerType.ShootingStar, look = star && now > _callNext;
            if (look) _callNext = now + 0.4f;
            foreach (var v in View.InSight)
            {
                if (Flat(v.transform.position - _goal) > reach) continue;
                n++;
                if (look) v.LookAt(_goal, 0.6f);
            }
            Note(n == 0 ? "Let go" : n == 1 ? "Let go: 1 villager" : $"Let go: {n} villagers");
            if (star) return;
            float k = Mathf.Clamp01((now - _since) / 2.5f);
            Rig.Shake(0.08f + 0.22f * k, 0.1f);
            if (Random.value < dt * (6 + 14 * k))
            {
                var by = Random.insideUnitCircle * 9f;
                View.Dust(TerrainBuilder.Ground(_goal.x + by.x, _goal.z + by.y), 1);
                View.Startle(_goal, 6f + 6f * k);
            }
            if (now < _callSound || !Audio) return;
            _callSound = now + 1.6f;
            Audio.At("rumble", _goal, 0.25f + 0.25f * k, 0.1f);
        }

        /// <summary>A few small words above the finger, as long as it is down.</summary>
        void Note(string what)
        {
            Caption = what; CaptionAt = _goal + Vector3.up * 3.4f; CaptionBest = false; CaptionSmall = true;
            _captionUntil = Time.unscaledTime + 0.15f;
        }

        /// <summary>How far it reaches. The ring closes in when its time runs out.</summary>
        void FarRing(float dt)
        {
            bool show = _grip == Grip.Called;
            _farShown = Mathf.MoveTowards(_farShown, show ? World.CanBeLed(_called) ? Mathf.Clamp01(0.25f + _callLeft / 2f) : 1 : 0, dt * 5);
            if (_farRing.gameObject.activeSelf != _farShown > 0) _farRing.gameObject.SetActive(_farShown > 0);
            if (_farShown <= 0) return;
            if (show)
            {
                _farRing.position = TerrainBuilder.Ground(_goal.x, _goal.z) + Vector3.up * 0.3f;
                _farMat.SetColor("_Color", Miracles.Of(_called).color);
            }
            // (a star or a tremor reaches further than the picture: there the ring only says where)
            float r = (World.CanBeLed(_called) ? ReachOf(_called) : 7f) * (1 + Mathf.Sin(Time.unscaledTime * 4f) * 0.015f) * _farShown;
            _farRing.localScale = new Vector3(r, 1, r);
        }
    }
}
