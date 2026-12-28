using System;
using System.Collections.Generic;
using GOA.Sim;
using UnityEngine;
using UnityEngine.UIElements;

namespace GOA.Game
{
    /// <summary>
    /// The "cause -> effect" card: when a chain reaction the player started settles down, show the path from their act
    /// to its latest consequence. Also the pop-in animation shared by banners and cards.
    /// </summary>
    public sealed partial class UIRoot
    {
        /// <summary>Everything that pops up near the bottom goes in this one column, so nothing can cover anything else.</summary>
        VisualElement _stack;
        VisualElement _chainLayer;
        SimEvent _chainLatest;
        float _chainSettleAt = -1, _chainNextAt;
        int _chainLinks;
        readonly List<(VisualElement e, float start, float dur)> _pops = new List<(VisualElement, float, float)>();
        VisualElement _barTop, _barBottom;
        float _dramaUntil, _bars;

        void BuildChainCard()
        {
            _chainLayer = new VisualElement { pickingMode = PickingMode.Ignore };
            _chainLayer.AddToClassList("chain-layer");
            _stack = new VisualElement { pickingMode = PickingMode.Ignore };
            _stack.AddToClassList("stack");
            _bannerLayer.Add(_stack);
            _stack.Add(_chainLayer);
            _barTop = new VisualElement { pickingMode = PickingMode.Ignore }; _barTop.AddToClassList("letterbox"); _barTop.AddToClassList("letterbox-top");
            _barBottom = new VisualElement { pickingMode = PickingMode.Ignore }; _barBottom.AddToClassList("letterbox"); _barBottom.AddToClassList("letterbox-bottom");
            _bannerLayer.Add(_barTop); _bannerLayer.Add(_barBottom);
            S.OnDrama += _ => { _dramaUntil = Time.unscaledTime + 3.2f; };
            S.OnGuide += id => { _guideId = id; _guideUntil = Time.unscaledTime + 40f; };
            S.OnActed += (r, i) => { if (r.ok) _guideId = -1; };
            S.OnChainLink += e =>
            {
                // keep the deepest link; show the card once the chain has been quiet for a moment
                // (a fall is there to be seen; what is worth telling is what came of it)
                bool plain = Slapstick(e), wasPlain = _chainLatest != null && Slapstick(_chainLatest);
                if (_chainLatest == null || (wasPlain && !plain) || (plain == wasPlain && (e.depth >= _chainLatest.depth || e.magnitude > _chainLatest.magnitude))) _chainLatest = e;
                _chainLinks++;
                _chainSettleAt = Time.unscaledTime + 2.2f;
            };
        }

        /// <summary>Called every frame from the main UI update.</summary>
        void TickChainCard()
        {
            float now = Time.unscaledTime;
            // cinematic bars slide in for the dramatic moment
            float want = now < _dramaUntil && !GameSettings.ReduceMotion && !_timelineOpen && _modal.childCount == 0 ? 1f : 0f;
            if (_timelineOpen) _bars = 0; // never over the Web of History
            _bars = Mathf.MoveTowards(_bars, want, Time.unscaledDeltaTime * 3f);
            float hgt = Mathf.SmoothStep(0, 1, _bars) * 9f;
            if (_barTop != null) { _barTop.style.height = new Length(hgt, LengthUnit.Percent); _barBottom.style.height = new Length(hgt, LengthUnit.Percent); }
            // like in the cinema: while the bars are in, nothing else is
            float calm = _veil != null ? 0 : 1 - Mathf.SmoothStep(0, 1, _bars * 2f);
            _hud.style.opacity = calm; _floating.style.opacity = calm; _stack.style.opacity = calm;
            for (int i = _pops.Count - 1; i >= 0; i--)
            {
                var (e, start, dur) = _pops[i];
                float u = Mathf.Clamp01((now - start) / dur);
                float k = 1 - Mathf.Pow(1 - u, 3);
                float overshoot = Mathf.Sin(u * Mathf.PI) * 0.04f;
                e.style.scale = new Scale(Vector3.one * (0.86f + 0.14f * k + overshoot));
                e.style.translate = new Translate(0, (1 - k) * -18, 0);
                if (u >= 1) _pops.RemoveAt(i);
            }
            if (_chainSettleAt < 0 || now < _chainSettleAt || _chainLatest == null || S.Score.Combo > 0) return;
            var last = _chainLatest;
            int links = _chainLinks;
            _chainSettleAt = -1; _chainLatest = null; _chainLinks = 0;
            if (S.Mode != SessionMode.Playing || links < 1 || _lesson != Lesson.None) return;
            // now and then, not after every single prank
            if (now < _chainNextAt && last.magnitude < 3) return;
            _chainNextAt = now + 40f;
            Soon("chain", Weight.Chain, 6.5f, 6f, () => ShowChainCard(last));
        }

        /// <summary>Slide and scale an element in, driven by our own clock.</summary>
        void PopIn(VisualElement e, float seconds = 0.38f)
        {
            if (GameSettings.ReduceMotion) return;
            e.style.scale = new Scale(Vector3.one * 0.86f);
            _pops.Add((e, Time.unscaledTime, seconds));
        }

        List<SimEvent> ChainTo(World w, SimEvent e)
        {
            var path = new List<SimEvent> { e };
            var cur = e;
            int guard = 0;
            while (cur.causes.Length > 0 && guard++ < 40)
            {
                SimEvent next = null;
                foreach (var c in cur.causes)
                {
                    if (c < 0) continue;
                    var ce = w.Ledger.Get(c);
                    if (ce == null) continue;
                    // follow the branch that leads back to the player
                    if (ce.IsIntervention || ce.roots.Length > 0) { if (next == null || ce.depth > next.depth) next = ce; }
                }
                if (next == null) break;
                path.Add(next);
                cur = next;
                if (cur.IsIntervention) break;
            }
            path.Reverse();
            return path;
        }

        VisualElement ShowChainCard(SimEvent last)
        {
            var w = S.World;
            if (w == null) return null;
            var path = ChainTo(w, last);
            if (path.Count < (Slapstick(last) ? 5 : 2)) return null; // two people falling over is no history lesson
            _chainLayer.Clear();
            var card = new VisualElement { pickingMode = PickingMode.Ignore };
            card.AddToClassList("chain-card");
            card.Add(L(path.Count >= 4 ? $"CHAIN REACTION · {path.Count - 1} LINKS" : "CAUSE AND EFFECT", "banner-kicker"));
            // show the start, the latest, and up to three links between
            var shown = new List<SimEvent>();
            if (path.Count <= 5) shown.AddRange(path);
            else { shown.Add(path[0]); shown.Add(path[1]); shown.Add(null); shown.Add(path[path.Count - 2]); shown.Add(path[path.Count - 1]); }
            for (int i = 0; i < shown.Count; i++)
            {
                var ev = shown[i];
                var row = new VisualElement { pickingMode = PickingMode.Ignore };
                row.AddToClassList("chain-row");
                if (i > 0) row.Add(L("»", "chain-arrow"));
                var lbl = L(ev == null ? "..." : ev.title, i == shown.Count - 1 ? "chain-last" : i == 0 ? "chain-first" : "chain-mid");
                lbl.pickingMode = PickingMode.Ignore;
                row.Add(lbl);
                card.Add(row);
            }
            var trace = Btn("Trace the chain", () => ShowEvent(last), "btn-ghost");
            var actions = new VisualElement(); actions.AddToClassList("popup-actions");
            actions.Add(trace); actions.Add(CloseX(card));
            card.Add(actions);
            _chainLayer.Add(card);
            PopIn(card);
            Audio?.TurningPoint(true);
            FadeOutAndRemove(card, 6500, 900);
            return card;
        }

        // ------------------------------------------------------------------ codex discovered: the reveal

        VisualElement _shimmer;
        float _shimmerStart = -10;

        VisualElement CodexReveal(Codex.Entry e)
        {
            _bannerLayer.Q(className: "codex-reveal")?.RemoveFromHierarchy();
            var wrap = new VisualElement { pickingMode = PickingMode.Ignore };
            wrap.AddToClassList("codex-reveal");
            var halo = new VisualElement { pickingMode = PickingMode.Ignore }; halo.AddToClassList("codex-halo");
            wrap.Add(halo);
            var card = new VisualElement(); card.AddToClassList("codex-card");
            card.Add(Medal(e, 84));
            card.Add(L($"NEW IN THE CODEX  ·  {Codex.FoundCount} OF {Codex.All.Length}", "codex-kicker"));
            card.Add(L(e.title, "codex-title"));
            card.Add(L(e.blurb, "codex-blurb"));
            _shimmer = new VisualElement { pickingMode = PickingMode.Ignore }; _shimmer.AddToClassList("codex-shimmer");
            card.Add(_shimmer);
            foreach (var ch in card.Children()) ch.pickingMode = PickingMode.Ignore;
            card.RegisterCallback<ClickEvent>(_ => wrap.RemoveFromHierarchy()); // tap to dismiss
            wrap.Add(card);
            _bannerLayer.Add(wrap);
            PopIn(card, 0.6f);
            _shimmerStart = Time.unscaledTime + 0.35f;
            S.View?.Celebrate(Rig.Target);
            Audio?.Ui("codex"); Audio?.TurningPoint(true);
            FadeOutAndRemove(wrap, 3000, 500);
            return wrap;
        }

        void TickShimmer()
        {
            if (_shimmer == null || _shimmer.panel == null) return;
            float u = Mathf.Clamp01((Time.unscaledTime - _shimmerStart) / 1.1f);
            _shimmer.style.left = new Length(-30 + u * 140, LengthUnit.Percent);
            _shimmer.style.opacity = u <= 0 || u >= 1 ? 0 : Mathf.Sin(u * Mathf.PI) * 0.85f;
        }
    }
}
