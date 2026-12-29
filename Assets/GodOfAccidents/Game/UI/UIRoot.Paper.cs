using System.Collections.Generic;
using GOA.Services;
using GOA.Sim;
using UnityEngine;
using UnityEngine.UIElements;

namespace GOA.Game
{
    /// <summary>The end of a day in the village: going to bed, and the morning paper about everything that went wrong.</summary>
    public sealed partial class UIRoot
    {
        Gazette.Paper _paper;                 // the last one, to read again
        VisualElement _paperSpin, _bedCard;
        float _paperAt;
        long _bedDay = -1;

        // ------------------------------------------------------------------ bedtime

        /// <summary>Once a night: nothing much happens now, so offer to go straight to the morning.</summary>
        void TickBedtime(bool night)
        {
            if (!night || S.SkippingNight) { if (_bedCard != null) { _bedCard.RemoveFromHierarchy(); _bedCard = null; } return; }
            long day = SimTime.DayIndex((long)S.DisplayTime + 6 * SimTime.Hour);   // the hours before dawn belong to the same night
            if (_bedDay == day || S.SpeedIndex > 2 || S.SpeedIndex == 0 || S.Score.Combo > 0 || _modal.childCount > 0) return;
            _bedDay = day;
            Soon("bed", Weight.Bed, 14f, 40f, () => S.SkippingNight || SimTime.DayIndex((long)S.DisplayTime + 6 * SimTime.Hour) != day ? null : BedCard());
        }

        VisualElement BedCard()
        {
            var card = Div("news", "news-bed");
            var words = new VisualElement(); words.style.flexShrink = 1;
            words.Add(L("GOOD NIGHT, THISTLEWICK", "news-kicker"));
            words.Add(L("The village is off to bed.", "news-title"));
            card.Add(words); card.Add(Spacer());
            card.Add(Btn("To the morning", () => { card.RemoveFromHierarchy(); S.SkipNight(); }, "btn-primary", "news-look"));
            card.Add(CloseX(card));
            _stack.Add(card);
            _bedCard = card;
            PopIn(card, 0.35f);
            FadeOutAndRemove(card, 14000, 500);
            return card;
        }

        // ------------------------------------------------------------------ the paper

        void MorningPaper(Gazette.Paper p)
        {
            if (_lesson != Lesson.None || !Playing) return;
            _paper = p;
            // whoever slept through the night has it on the breakfast table; everybody else can pick it up
            if (p.waited && !p.Quiet && _modal.childCount == 0 && !_timelineOpen) { ShowPaper(p); return; }
            Soon("paper", Weight.Paper, 12f, 90f, () => PaperCard(p));
        }

        VisualElement PaperCard(Gazette.Paper p)
        {
            var card = Div("news", "news-paper");
            card.Add(new UIIcon("paper", 30) { Tint = new Color(0.24f, 0.18f, 0.12f) });
            var words = new VisualElement(); words.style.flexShrink = 1; words.style.marginLeft = 10;
            words.Add(L("THE THISTLEWICK GAZETTE", "news-kicker"));
            words.Add(L(p.stories[0].head, "news-title"));
            card.Add(words); card.Add(Spacer());
            if (!p.Quiet) card.Add(Btn("Read", () => { card.RemoveFromHierarchy(); ShowPaper(p); }, "btn-primary", "news-look"));
            card.Add(CloseX(card));
            _stack.Add(card);
            Audio?.Ui("paper");
            PopIn(card, 0.35f);
            FadeOutAndRemove(card, 12000, 500);
            return card;
        }

        void ShowPaper(Gazette.Paper p, bool again = false)
        {
            S.SetModal(true);
            Show(_hud, false);
            _bannerLayer.Q(className: "codex-reveal")?.RemoveFromHierarchy();
            _bannerEl?.RemoveFromHierarchy();
            var dim = Div("screen", "dim");
            var page = Div("paper");
            page.Add(L("The Thistlewick Gazette", "paper-name"));
            page.Add(RowOf("paper-date", L("No. " + p.number), Spacer(), L(p.date), Spacer(), L("One turnip")));

            var scroll = Scroll(); scroll.AddToClassList("modal-scroll");
            page.Add(scroll);
            var lead = p.stories[0];
            scroll.Add(L(lead.head, "paper-head"));
            var top = Div("paper-top"); scroll.Add(top);
            var plate = Div("paper-plate"); top.Add(plate);
            var words = Div("paper-words"); top.Add(words);
            var photo = Div("paper-photo"); plate.Add(photo);
            long taken = 0;
            var picture = lead.act != null ? S.Photo.Of(lead.act.id, out taken) : null;
            if (picture != null)
            {
                photo.style.backgroundImage = Background.FromRenderTexture(picture);
                plate.Add(L(Gazette.Caption(taken), "paper-caption"));
            }
            else photo.Add(new UIIcon(lead.icon, 120) { Tint = new Color(0.24f, 0.18f, 0.12f) });
            words.Add(L(lead.text, "paper-lead"));
            if (p.stories.Count > 1)
            {
                var columns = Div("paper-columns");
                for (int i = 1; i < p.stories.Count; i++)
                {
                    var c = Div("paper-column");
                    if (i > 1) c.AddToClassList("paper-column-next");
                    c.Add(L(p.stories[i].head, "paper-small-head"));
                    c.Add(L(p.stories[i].text, "paper-small"));
                    columns.Add(c);
                }
                words.Add(columns);
            }

            // what it was worth
            var sum = Div("paper-sum");
            var stars = Row();
            for (int i = 0; i < 3; i++) stars.Add(new UIIcon(i < p.stars ? "star" : "starEmpty", 30) { Tint = i < p.stars ? new Color(0.86f, 0.45f, 0.1f) : new Color(0.3f, 0.22f, 0.15f) });
            sum.Add(stars);
            var facts = new VisualElement(); facts.style.marginLeft = 10; facts.style.flexShrink = 1;
            var made = Div("paper-made");
            made.Add(L($"{N(p.points)} mischief", "paper-points"));
            if (p.bonus > 0) made.Add(L($"+{N(p.bonus)} for {(p.stars == 1 ? "the star" : p.stars == 2 ? "two stars" : "three stars")}", "paper-bonus"));
            facts.Add(made);
            facts.Add(L((p.best ? "Your best day yet!" : $"Best day: {N(Profile.Data.bestDay)}") + $"  ·  {p.toppled} toppled  ·  longest run {p.longest}", "paper-small"));
            sum.Add(facts);
            page.Add(sum);

            var buttons = Div("paper-buttons");
            if (!again && !p.doubled && p.points >= 100 && CanOffer(Placements.DoublePaper))
            {
                Button twice = null;
                twice = Btn($"Double it: +{N(p.points)}  (watch ad)", () => Rewarded(Placements.DoublePaper, () =>
                {
                    if (p.doubled) return;
                    p.doubled = true;
                    S.Score.Give(p.points);
                    Audio?.Ui("coins");
                    twice.RemoveFromHierarchy();
                    facts.Insert(1, L($"+{N(p.points)} once more", "paper-points", "paper-twice"));
                }), "btn-ad", "paper-ad");
                buttons.Add(twice);
            }
            System.Action shut = () =>
            {
                CloseModal(dim);
                if (again) return;
                if (Rig.Follow == null) LookHome(1.8f);   // a new day
                if (_modal.childCount == 0 && !p.doubled && Profile.Data.papers >= 3) Svc.Ads.TryShowInterstitial(Placements.MorningPaper);
            };
            dim.userData = shut;    // for GoBack
            buttons.Add(Btn("Good morning", shut, "btn-primary", "paper-go"));
            // a quick round before the day begins; the village waits exactly as it is
            if (!again && Rush.Open && Profile.Data.guided) buttons.Add(Btn("Today's Rush", ToRush, "paper-rush"));
            page.Add(buttons);
            dim.Add(page);
            _modal.Add(dim);
            _paperSpin = page; _paperAt = Time.unscaledTime;
            Audio?.Ui("paper");
            if (p.stars == 3) Audio?.Ui("tada");
        }

        static VisualElement RowOf(string cls, params VisualElement[] kids) { var r = Row(kids); r.AddToClassList(cls); return r; }

        /// <summary>It spins onto the table, the way papers do in old films.</summary>
        void TickPaper()
        {
            if (_paperSpin == null) return;
            const float Takes = 0.62f;
            float u = GameSettings.ReduceMotion ? 1 : Mathf.Clamp01((Time.unscaledTime - _paperAt) / Takes);
            float left = Mathf.Pow(1 - u, 2.2f);
            _paperSpin.style.rotate = new Rotate(new Angle(-1.2f + left * -640f, AngleUnit.Degree));
            float s = Mathf.Lerp(1f, 0.08f, left);
            _paperSpin.style.scale = new Scale(new Vector3(s, s, 1));
            _paperSpin.style.opacity = Mathf.Clamp01(u * 5);
            if (u >= 1) _paperSpin = null;
        }
    }
}
