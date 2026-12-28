using UnityEngine;
using UnityEngine.UIElements;

namespace GOA.Game
{
    /// <summary>Resolution-independent vector icons drawn with Painter2D (no textures, no font glyph dependence).</summary>
    public sealed class UIIcon : VisualElement
    {
        public string Kind;
        public Color Tint = new Color(0.98f, 0.9f, 0.72f);

        public UIIcon(string kind, float size)
        {
            Kind = kind;
            pickingMode = PickingMode.Ignore;
            style.width = size; style.height = size;
            style.flexShrink = 0;
            generateVisualContent += Draw;
        }

        static readonly Color Ink = new Color(0.14f, 0.09f, 0.08f);

        /// <summary>Only the outline, filled in one colour: something that has not been found yet.</summary>
        public bool Silhouette;
        Color Dark => Silhouette ? Tint : Ink;

        public void Set(string kind) { Kind = kind; MarkDirtyRepaint(); }

        void Draw(MeshGenerationContext ctx)
        {
            var p = ctx.painter2D;
            var r = contentRect;
            float s = Mathf.Min(r.width, r.height);
            Vector2 c = r.center;
            Vector2 P(float x, float y) => c + new Vector2(x, y) * s * 0.5f;
            p.strokeColor = Tint; p.fillColor = Tint;
            p.lineWidth = Mathf.Max(1.5f, s * 0.07f);
            p.lineCap = LineCap.Round; p.lineJoin = LineJoin.Round;
            void Dot(float x, float y, float rad) { p.BeginPath(); p.Arc(P(x, y), s * rad, 0, 360); p.Fill(); }
            void Ring(float x, float y, float rad) { p.BeginPath(); p.Arc(P(x, y), s * rad, 0, 360); p.Stroke(); }
            void Bow(float x, float y, float rad, float from, float to) { p.BeginPath(); p.Arc(P(x, y), s * rad, from, to); p.Stroke(); }
            void Path(float[] xy) { p.BeginPath(); p.MoveTo(P(xy[0], xy[1])); for (int i = 2; i < xy.Length; i += 2) p.LineTo(P(xy[i], xy[i + 1])); }
            void Line(params float[] xy) { Path(xy); p.Stroke(); }
            void Shape(params float[] xy) { Path(xy); p.ClosePath(); p.Fill(); }
            void Blob(float x, float y, float w, float h)
            {
                const float K = 0.5523f;
                p.BeginPath(); p.MoveTo(P(x - w, y));
                p.BezierCurveTo(P(x - w, y - h * K), P(x - w * K, y - h), P(x, y - h)); p.BezierCurveTo(P(x + w * K, y - h), P(x + w, y - h * K), P(x + w, y));
                p.BezierCurveTo(P(x + w, y + h * K), P(x + w * K, y + h), P(x, y + h)); p.BezierCurveTo(P(x - w * K, y + h), P(x - w, y + h * K), P(x - w, y));
                p.ClosePath(); p.Fill();
            }
            void Heart(float x, float y, float k)
            {
                p.BeginPath(); p.MoveTo(P(x, y + 0.75f * k));
                p.BezierCurveTo(P(x - 1.3f * k, y - 0.05f * k), P(x - 0.75f * k, y - 1.0f * k), P(x, y - 0.32f * k));
                p.BezierCurveTo(P(x + 0.75f * k, y - 1.0f * k), P(x + 1.3f * k, y - 0.05f * k), P(x, y + 0.75f * k));
                p.ClosePath(); p.Fill();
            }
            void Slab(float x, float y, float w, float h, float lean)
            {
                float a = lean * Mathf.Deg2Rad, dx = Mathf.Cos(a), dy = Mathf.Sin(a);
                Shape(x - dx * w / 2, y - dy * w / 2, x + dx * w / 2, y + dy * w / 2, x + dx * w / 2 + dy * h, y + dy * w / 2 - dx * h, x - dx * w / 2 + dy * h, y - dy * w / 2 - dx * h);
            }
            void Pen() { p.fillColor = p.strokeColor = Dark; }
            switch (Kind)
            {
                case "barrel":
                    p.BeginPath(); p.MoveTo(P(-0.42f, -0.72f)); p.LineTo(P(0.42f, -0.72f)); p.BezierCurveTo(P(0.74f, -0.26f), P(0.74f, 0.26f), P(0.42f, 0.72f));
                    p.LineTo(P(-0.42f, 0.72f)); p.BezierCurveTo(P(-0.74f, 0.26f), P(-0.74f, -0.26f), P(-0.42f, -0.72f)); p.ClosePath(); p.Fill();
                    Pen(); p.lineCap = LineCap.Butt; Line(-0.57f, -0.36f, 0.57f, -0.36f); Line(-0.57f, 0.36f, 0.57f, 0.36f);
                    p.lineWidth *= 0.55f; Line(-0.2f, -0.68f, -0.2f, 0.68f); Line(0.2f, -0.68f, 0.2f, 0.68f);
                    break;
                case "goat":
                    p.lineWidth = s * 0.09f;
                    p.BeginPath(); p.MoveTo(P(-0.16f, -0.36f)); p.BezierCurveTo(P(-0.2f, -0.78f), P(-0.5f, -0.9f), P(-0.72f, -0.62f)); p.Stroke();
                    p.BeginPath(); p.MoveTo(P(0.16f, -0.36f)); p.BezierCurveTo(P(0.2f, -0.78f), P(0.5f, -0.9f), P(0.72f, -0.62f)); p.Stroke();
                    Shape(-0.3f, -0.4f, 0.3f, -0.4f, 0.24f, 0.28f, 0.1f, 0.48f, -0.1f, 0.48f, -0.24f, 0.28f);
                    Shape(-0.28f, -0.28f, -0.74f, -0.14f, -0.28f, 0f); Shape(0.28f, -0.28f, 0.74f, -0.14f, 0.28f, 0f);
                    Shape(-0.1f, 0.4f, 0.1f, 0.4f, 0f, 0.88f);
                    Pen(); Dot(-0.14f, -0.12f, 0.045f); Dot(0.14f, -0.12f, 0.045f);
                    break;
                case "melon":
                    p.BeginPath(); p.Arc(P(0, -0.32f), s * 0.44f, 0, 180); p.ClosePath(); p.Fill();
                    Pen(); Bow(0, -0.32f, 0.35f, 6, 174); Dot(-0.34f, -0.1f, 0.036f); Dot(0, -0.1f, 0.036f); Dot(0.34f, -0.1f, 0.036f); Dot(-0.17f, 0.12f, 0.036f); Dot(0.17f, 0.12f, 0.036f);
                    break;
                case "bonk":
                    Dot(0, 0.34f, 0.24f);
                    Star(p, P(-0.58f, -0.22f), s * 0.13f, s * 0.055f, 5); Star(p, P(0, -0.62f), s * 0.15f, s * 0.062f, 5); Star(p, P(0.58f, -0.22f), s * 0.13f, s * 0.055f, 5);
                    Pen(); p.lineWidth *= 0.8f; Line(-0.28f, 0.2f, -0.12f, 0.36f); Line(-0.12f, 0.2f, -0.28f, 0.36f); Line(0.28f, 0.2f, 0.12f, 0.36f); Line(0.12f, 0.2f, 0.28f, 0.36f);
                    break;
                case "domino": Slab(-0.62f, 0.62f, 0.22f, 1.2f, 0); Slab(-0.2f, 0.62f, 0.22f, 1.2f, 17); Slab(0.2f, 0.64f, 0.22f, 1.0f, 46); break;
                case "bee":
                    p.lineWidth *= 0.85f; Ring(-0.2f, -0.44f, 0.16f); Ring(0.26f, -0.44f, 0.16f);
                    Blob(0.02f, 0.16f, 0.66f, 0.42f); Shape(-0.56f, 0.06f, -0.56f, 0.28f, -0.92f, 0.17f);
                    Pen(); p.lineWidth = s * 0.085f; p.lineCap = LineCap.Butt; Line(-0.26f, -0.2f, -0.26f, 0.52f); Line(0.06f, -0.25f, 0.06f, 0.57f); Dot(0.42f, 0.08f, 0.045f);
                    break;
                case "ghost":
                    p.BeginPath(); p.MoveTo(P(-0.54f, 0.74f)); p.LineTo(P(-0.54f, -0.1f)); p.BezierCurveTo(P(-0.54f, -0.94f), P(0.54f, -0.94f), P(0.54f, -0.1f)); p.LineTo(P(0.54f, 0.74f));
                    p.LineTo(P(0.27f, 0.48f)); p.LineTo(P(0, 0.74f)); p.LineTo(P(-0.27f, 0.48f)); p.ClosePath(); p.Fill();
                    Pen(); Dot(-0.2f, -0.16f, 0.06f); Dot(0.2f, -0.16f, 0.06f); Blob(0, 0.16f, 0.1f, 0.15f);
                    break;
                case "bell":
                    Dot(0, 0.62f, 0.09f); Dot(0, -0.72f, 0.065f);
                    p.BeginPath(); p.MoveTo(P(-0.68f, 0.46f)); p.BezierCurveTo(P(-0.32f, 0.2f), P(-0.54f, -0.68f), P(0, -0.68f)); p.BezierCurveTo(P(0.54f, -0.68f), P(0.32f, 0.2f), P(0.68f, 0.46f)); p.ClosePath(); p.Fill();
                    break;
                case "laugh":
                    Dot(0, 0, 0.41f);
                    Pen(); Bow(-0.32f, -0.12f, 0.09f, 180, 360); Bow(0.32f, -0.12f, 0.09f, 180, 360);
                    p.BeginPath(); p.Arc(P(0, 0.12f), s * 0.23f, 0, 180); p.ClosePath(); p.Fill();
                    break;
                case "bang":
                    Star(p, c, s * 0.49f, s * 0.29f, 9);
                    Pen(); p.lineWidth = s * 0.12f; Line(0, -0.36f, 0, 0.08f); Dot(0, 0.4f, 0.07f);
                    break;
                case "pins":
                    for (int i = -1; i <= 1; i++)
                    {
                        float x = i * 0.52f;
                        Dot(x, -0.52f, 0.105f); Shape(x - 0.09f, -0.4f, x + 0.09f, -0.4f, x + 0.21f, 0.28f, x + 0.13f, 0.7f, x - 0.13f, 0.7f, x - 0.21f, 0.28f);
                    }
                    break;
                case "bag":
                    Shape(-0.66f, -0.04f, 0.66f, -0.04f, 0.46f, 0.68f, -0.46f, 0.68f); Bow(0, -0.04f, 0.26f, 180, 360);
                    Pen(); p.lineWidth *= 0.7f; Line(-0.52f, 0.2f, 0.52f, 0.2f); Line(-0.46f, 0.43f, 0.46f, 0.43f);
                    break;
                case "bulb":
                    Dot(0, -0.16f, 0.28f); Shape(-0.27f, 0.2f, 0.27f, 0.2f, 0.18f, 0.46f, -0.18f, 0.46f); Line(-0.14f, 0.64f, 0.14f, 0.64f);
                    Line(0.76f, -0.16f, 0.9f, -0.16f); Line(-0.76f, -0.16f, -0.9f, -0.16f); Line(0.54f, -0.7f, 0.64f, -0.8f); Line(-0.54f, -0.7f, -0.64f, -0.8f); Line(0, -0.92f, 0, -0.88f);
                    break;
                case "hammer":
                    p.lineWidth = s * 0.12f; Line(-0.58f, 0.68f, 0.16f, -0.14f);
                    Shape(-0.3f, -0.36f, -0.02f, -0.68f, 0.7f, -0.04f, 0.42f, 0.28f);
                    break;
                case "friends":
                    for (int i = -1; i <= 1; i += 2) { Dot(i * 0.4f, -0.1f, 0.15f); p.BeginPath(); p.Arc(P(i * 0.4f, 0.68f), s * 0.2f, 180, 360); p.ClosePath(); p.Fill(); }
                    Heart(0, -0.62f, 0.26f);
                    break;
                case "heart": Heart(0, 0.04f, 1f); break;
                case "rings":
                    p.lineWidth = s * 0.09f; Ring(-0.28f, 0.22f, 0.23f); Ring(0.28f, 0.22f, 0.23f);
                    Shape(0.28f, -0.3f, 0.08f, -0.56f, 0.18f, -0.74f, 0.38f, -0.74f, 0.48f, -0.56f);
                    break;
                case "baby":
                    Dot(0, 0.06f, 0.36f); Dot(-0.72f, 0.1f, 0.09f); Dot(0.72f, 0.1f, 0.09f);
                    Pen(); Dot(-0.27f, 0.02f, 0.05f); Dot(0.27f, 0.02f, 0.05f); Bow(0, 0.18f, 0.13f, 20, 160); Bow(0.03f, -0.5f, 0.07f, 60, 330);
                    break;
                case "flame":
                    p.BeginPath(); p.MoveTo(P(0.04f, -0.86f)); p.BezierCurveTo(P(0.08f, -0.42f), P(0.6f, -0.2f), P(0.56f, 0.28f)); p.BezierCurveTo(P(0.5f, 0.88f), P(-0.5f, 0.88f), P(-0.56f, 0.28f));
                    p.BezierCurveTo(P(-0.58f, 0f), P(-0.36f, -0.12f), P(-0.3f, -0.4f)); p.BezierCurveTo(P(-0.12f, -0.24f), P(-0.02f, -0.5f), P(0.04f, -0.86f)); p.ClosePath(); p.Fill();
                    Pen(); p.BeginPath(); p.MoveTo(P(0.02f, -0.02f)); p.BezierCurveTo(P(0.06f, 0.16f), P(0.28f, 0.24f), P(0.24f, 0.44f)); p.BezierCurveTo(P(0.2f, 0.68f), P(-0.2f, 0.68f), P(-0.24f, 0.44f));
                    p.BezierCurveTo(P(-0.26f, 0.24f), P(-0.04f, 0.2f), P(0.02f, -0.02f)); p.ClosePath(); p.Fill();
                    break;
                case "ruin":
                    Shape(-0.72f, 0.7f, -0.72f, -0.14f, -0.44f, 0.12f, -0.22f, -0.44f, 0.02f, -0.02f, 0.26f, -0.68f, 0.46f, -0.1f, 0.72f, -0.32f, 0.72f, 0.7f);
                    Pen(); Shape(-0.16f, 0.7f, -0.16f, 0.26f, 0.16f, 0.26f, 0.16f, 0.7f);
                    break;
                case "shield":
                    p.BeginPath(); p.MoveTo(P(0, -0.84f)); p.LineTo(P(0.64f, -0.58f)); p.BezierCurveTo(P(0.68f, 0.2f), P(0.4f, 0.62f), P(0, 0.88f)); p.BezierCurveTo(P(-0.4f, 0.62f), P(-0.68f, 0.2f), P(-0.64f, -0.58f)); p.ClosePath(); p.Fill();
                    Pen(); Star(p, P(0, -0.02f), s * 0.2f, s * 0.085f, 5);
                    break;
                case "cart":
                    p.BeginPath(); p.Arc(P(-0.06f, -0.3f), s * 0.26f, 180, 360); p.ClosePath(); p.Fill();
                    Shape(-0.76f, -0.26f, 0.62f, -0.26f, 0.5f, 0.2f, -0.62f, 0.2f); Line(0.62f, -0.2f, 0.9f, -0.4f); Ring(-0.32f, 0.5f, 0.14f); Ring(0.24f, 0.5f, 0.14f);
                    Pen(); p.lineWidth *= 0.6f; Line(-0.68f, -0.03f, 0.55f, -0.03f);
                    break;
                case "well":
                    Shape(-0.5f, 0.14f, 0.5f, 0.14f, 0.5f, 0.74f, -0.5f, 0.74f); Line(-0.38f, 0.14f, -0.38f, -0.3f); Line(0.38f, 0.14f, 0.38f, -0.3f); Shape(-0.74f, -0.24f, 0, -0.82f, 0.74f, -0.24f);
                    Pen(); p.lineWidth *= 0.6f; Line(-0.46f, 0.43f, 0.46f, 0.43f); Line(-0.18f, 0.18f, -0.18f, 0.43f); Line(0.18f, 0.18f, 0.18f, 0.43f); Line(0, 0.45f, 0, 0.7f);
                    break;
                case "bread":
                    Blob(0, 0.08f, 0.8f, 0.46f);
                    Pen(); Line(-0.42f, -0.12f, -0.26f, 0.2f); Line(-0.08f, -0.18f, 0.08f, 0.16f); Line(0.26f, -0.12f, 0.42f, 0.18f);
                    break;
                case "crown":
                    Shape(-0.6f, 0.3f, -0.74f, -0.4f, -0.34f, -0.04f, 0, -0.62f, 0.34f, -0.04f, 0.74f, -0.4f, 0.6f, 0.3f); Shape(-0.6f, 0.42f, 0.6f, 0.42f, 0.6f, 0.62f, -0.6f, 0.62f);
                    Dot(-0.74f, -0.46f, 0.055f); Dot(0, -0.68f, 0.055f); Dot(0.74f, -0.46f, 0.055f);
                    break;
                case "gear":
                    for (int i = 0; i < 8; i++) Slab(Mathf.Sin(i * Mathf.PI / 4) * 0.5f, -Mathf.Cos(i * Mathf.PI / 4) * 0.5f, 0.26f, 0.34f, i * 45);
                    Dot(0, 0, 0.32f); Pen(); Dot(0, 0, 0.13f);
                    break;
                case "hourglass":
                    Shape(-0.48f, -0.62f, 0.48f, -0.62f, 0.04f, 0f, 0.48f, 0.62f, -0.48f, 0.62f, -0.04f, 0f); Line(-0.58f, -0.74f, 0.58f, -0.74f); Line(-0.58f, 0.74f, 0.58f, 0.74f);
                    break;
                case "nudge":
                    p.BeginPath(); p.Arc(P(-0.35f, 0.2f), s * 0.2f, 0, 360); p.Fill();
                    p.BeginPath(); p.MoveTo(P(-0.05f, 0.2f)); p.LineTo(P(0.7f, 0.2f)); p.Stroke();
                    p.BeginPath(); p.MoveTo(P(0.45f, -0.05f)); p.LineTo(P(0.72f, 0.2f)); p.LineTo(P(0.45f, 0.45f)); p.Stroke();
                    p.BeginPath(); p.MoveTo(P(-0.7f, 0.55f)); p.LineTo(P(0.75f, 0.55f)); p.Stroke();
                    break;
                case "gust":
                    p.BeginPath(); p.MoveTo(P(-0.75f, -0.35f)); p.BezierCurveTo(P(-0.1f, -0.35f), P(0.5f, -0.35f), P(0.5f, -0.6f)); p.Stroke();
                    p.BeginPath(); p.MoveTo(P(-0.75f, 0.0f)); p.BezierCurveTo(P(0.1f, 0f), P(0.75f, 0f), P(0.7f, -0.25f)); p.Stroke();
                    p.BeginPath(); p.MoveTo(P(-0.55f, 0.35f)); p.BezierCurveTo(P(0f, 0.35f), P(0.45f, 0.35f), P(0.45f, 0.62f)); p.Stroke();
                    break;
                case "distract":
                    Star(p, c, s * 0.42f, s * 0.12f, 4);
                    p.BeginPath(); p.Arc(P(0.55f, -0.55f), s * 0.07f, 0, 360); p.Fill();
                    p.BeginPath(); p.Arc(P(-0.55f, 0.5f), s * 0.05f, 0, 360); p.Fill();
                    break;
                case "beckon":
                    // two figures, one drawn toward the other
                    p.BeginPath(); p.Arc(P(-0.55f, -0.35f), s * 0.11f, 0, 360); p.Fill();
                    p.BeginPath(); p.MoveTo(P(-0.75f, 0.55f)); p.LineTo(P(-0.55f, -0.12f)); p.LineTo(P(-0.35f, 0.55f)); p.ClosePath(); p.Fill();
                    p.BeginPath(); p.Arc(P(0.55f, -0.35f), s * 0.11f, 0, 360); p.Fill();
                    p.BeginPath(); p.MoveTo(P(0.35f, 0.55f)); p.LineTo(P(0.55f, -0.12f)); p.LineTo(P(0.75f, 0.55f)); p.ClosePath(); p.Fill();
                    p.BeginPath(); p.MoveTo(P(-0.32f, -0.6f)); p.BezierCurveTo(P(-0.1f, -0.85f), P(0.1f, -0.85f), P(0.3f, -0.62f)); p.Stroke();
                    p.BeginPath(); p.MoveTo(P(0.3f, -0.62f)); p.LineTo(P(0.12f, -0.66f)); p.MoveTo(P(0.3f, -0.62f)); p.LineTo(P(0.26f, -0.8f)); p.Stroke();
                    break;
                case "drop":
                    p.BeginPath(); p.MoveTo(P(-0.75f, -0.45f)); p.LineTo(P(-0.25f, -0.1f)); p.LineTo(P(0f, -0.35f)); p.LineTo(P(0.25f, -0.1f)); p.LineTo(P(0.75f, -0.45f)); p.Stroke();
                    p.BeginPath(); p.Arc(P(0f, 0.45f), s * 0.13f, 0, 360); p.Fill();
                    p.BeginPath(); p.MoveTo(P(0f, -0.05f)); p.LineTo(P(0f, 0.22f)); p.Stroke();
                    break;
                case "lock":
                    p.BeginPath(); p.MoveTo(P(-0.3f, -0.05f)); p.LineTo(P(-0.3f, -0.3f)); p.BezierCurveTo(P(-0.3f, -0.7f), P(0.3f, -0.7f), P(0.3f, -0.3f)); p.LineTo(P(0.3f, -0.05f)); p.Stroke();
                    p.BeginPath(); p.MoveTo(P(-0.45f, -0.05f)); p.LineTo(P(0.45f, -0.05f)); p.LineTo(P(0.45f, 0.6f)); p.LineTo(P(-0.45f, 0.6f)); p.ClosePath(); p.Fill();
                    break;
                case "pause":
                    p.BeginPath(); p.MoveTo(P(-0.25f, -0.5f)); p.LineTo(P(-0.25f, 0.5f)); p.Stroke();
                    p.BeginPath(); p.MoveTo(P(0.25f, -0.5f)); p.LineTo(P(0.25f, 0.5f)); p.Stroke();
                    break;
                case "play1": Tri(p, P(-0.3f, -0.5f), P(0.45f, 0), P(-0.3f, 0.5f)); break;
                case "play2": Tri(p, P(-0.6f, -0.45f), P(0f, 0), P(-0.6f, 0.45f)); Tri(p, P(0f, -0.45f), P(0.6f, 0), P(0f, 0.45f)); break;
                case "play3": Tri(p, P(-0.8f, -0.4f), P(-0.3f, 0), P(-0.8f, 0.4f)); Tri(p, P(-0.3f, -0.4f), P(0.2f, 0), P(-0.3f, 0.4f)); Tri(p, P(0.2f, -0.4f), P(0.7f, 0), P(0.2f, 0.4f)); break;
                case "play4":
                    Tri(p, P(-0.75f, -0.4f), P(-0.2f, 0), P(-0.75f, 0.4f)); Tri(p, P(-0.2f, -0.4f), P(0.35f, 0), P(-0.2f, 0.4f));
                    p.BeginPath(); p.MoveTo(P(0.55f, -0.45f)); p.LineTo(P(0.55f, 0.45f)); p.Stroke();
                    break;
                case "ages":
                    p.BeginPath(); p.Arc(c, s * 0.42f, 0, 360); p.Stroke();
                    p.BeginPath(); p.MoveTo(c); p.LineTo(P(0f, -0.55f)); p.Stroke();
                    p.BeginPath(); p.MoveTo(c); p.LineTo(P(0.4f, 0.1f)); p.Stroke();
                    break;
                case "timeline":
                    p.BeginPath(); p.MoveTo(P(-0.8f, 0.4f)); p.BezierCurveTo(P(-0.3f, 0.4f), P(-0.3f, -0.4f), P(0.2f, -0.4f)); p.LineTo(P(0.8f, -0.4f)); p.Stroke();
                    p.BeginPath(); p.MoveTo(P(-0.1f, 0.4f)); p.LineTo(P(0.8f, 0.4f)); p.Stroke();
                    p.BeginPath(); p.Arc(P(-0.8f, 0.4f), s * 0.1f, 0, 360); p.Fill();
                    p.BeginPath(); p.Arc(P(0.8f, -0.4f), s * 0.1f, 0, 360); p.Fill();
                    p.BeginPath(); p.Arc(P(0.8f, 0.4f), s * 0.1f, 0, 360); p.Fill();
                    break;
                case "menu":
                    for (int i = -1; i <= 1; i++) { p.BeginPath(); p.MoveTo(P(-0.55f, i * 0.4f)); p.LineTo(P(0.55f, i * 0.4f)); p.Stroke(); }
                    break;
                case "book":
                    p.BeginPath(); p.MoveTo(P(0, -0.4f)); p.LineTo(P(-0.75f, -0.55f)); p.LineTo(P(-0.75f, 0.45f)); p.LineTo(P(0, 0.6f)); p.LineTo(P(0.75f, 0.45f)); p.LineTo(P(0.75f, -0.55f)); p.ClosePath(); p.Stroke();
                    p.BeginPath(); p.MoveTo(P(0, -0.4f)); p.LineTo(P(0, 0.6f)); p.Stroke();
                    break;
                case "eye":
                    p.BeginPath(); p.MoveTo(P(-0.8f, 0)); p.BezierCurveTo(P(-0.35f, -0.6f), P(0.35f, -0.6f), P(0.8f, 0)); p.BezierCurveTo(P(0.35f, 0.6f), P(-0.35f, 0.6f), P(-0.8f, 0)); p.Stroke();
                    p.BeginPath(); p.Arc(c, s * 0.15f, 0, 360); p.Fill();
                    break;
                case "star":
                    Star(p, c, s * 0.45f, s * 0.2f, 5);
                    break;
                case "starEmpty":
                    p.fillColor = new Color(Tint.r, Tint.g, Tint.b, 0.2f);
                    Star(p, c, s * 0.45f, s * 0.2f, 5);
                    break;
                case "energy":
                    p.BeginPath(); p.MoveTo(P(0.15f, -0.8f)); p.LineTo(P(-0.4f, 0.1f)); p.LineTo(P(0.0f, 0.1f)); p.LineTo(P(-0.15f, 0.8f)); p.LineTo(P(0.4f, -0.1f)); p.LineTo(P(0.0f, -0.1f)); p.ClosePath(); p.Fill();
                    break;
                case "ad":
                    p.BeginPath(); p.MoveTo(P(-0.7f, -0.5f)); p.LineTo(P(0.7f, -0.5f)); p.LineTo(P(0.7f, 0.5f)); p.LineTo(P(-0.7f, 0.5f)); p.ClosePath(); p.Stroke();
                    Tri(p, P(-0.2f, -0.25f), P(0.3f, 0), P(-0.2f, 0.25f));
                    break;
                case "close":
                    p.BeginPath(); p.MoveTo(P(-0.5f, -0.5f)); p.LineTo(P(0.5f, 0.5f)); p.Stroke();
                    p.BeginPath(); p.MoveTo(P(0.5f, -0.5f)); p.LineTo(P(-0.5f, 0.5f)); p.Stroke();
                    break;
                case "check":
                    p.BeginPath(); p.MoveTo(P(-0.55f, 0.05f)); p.LineTo(P(-0.15f, 0.45f)); p.LineTo(P(0.6f, -0.45f)); p.Stroke();
                    break;
                case "frog":
                    p.BeginPath(); p.MoveTo(P(-0.78f, 0.12f)); p.BezierCurveTo(P(-0.78f, -0.42f), P(0.78f, -0.42f), P(0.78f, 0.12f)); p.BezierCurveTo(P(0.78f, 0.78f), P(-0.78f, 0.78f), P(-0.78f, 0.12f)); p.ClosePath(); p.Fill();
                    p.BeginPath(); p.Arc(P(-0.42f, -0.34f), s * 0.14f, 0, 360); p.Fill();
                    p.BeginPath(); p.Arc(P(0.42f, -0.34f), s * 0.14f, 0, 360); p.Fill();
                    p.fillColor = p.strokeColor = Dark;
                    p.BeginPath(); p.Arc(P(-0.42f, -0.38f), s * 0.06f, 0, 360); p.Fill();
                    p.BeginPath(); p.Arc(P(0.42f, -0.38f), s * 0.06f, 0, 360); p.Fill();
                    p.BeginPath(); p.MoveTo(P(-0.45f, 0.2f)); p.BezierCurveTo(P(-0.2f, 0.46f), P(0.2f, 0.46f), P(0.45f, 0.2f)); p.Stroke();
                    break;
                case "dance":
                    p.BeginPath(); p.Arc(P(0.08f, -0.62f), s * 0.11f, 0, 360); p.Fill();
                    p.lineWidth = s * 0.095f;
                    p.BeginPath(); p.MoveTo(P(0.05f, -0.34f)); p.LineTo(P(-0.05f, 0.14f)); p.Stroke();
                    p.BeginPath(); p.MoveTo(P(-0.55f, -0.62f)); p.LineTo(P(-0.32f, -0.28f)); p.LineTo(P(0.04f, -0.28f)); p.LineTo(P(0.42f, -0.12f)); p.LineTo(P(0.66f, -0.46f)); p.Stroke();
                    p.BeginPath(); p.MoveTo(P(-0.62f, 0.62f)); p.LineTo(P(-0.42f, 0.28f)); p.LineTo(P(-0.05f, 0.14f)); p.LineTo(P(0.28f, 0.42f)); p.LineTo(P(0.2f, 0.8f)); p.Stroke();
                    break;
                case "coins":
                    for (int i = 0; i < 3; i++)
                    {
                        var at = i == 0 ? P(0.02f, -0.4f) : i == 1 ? P(-0.4f, 0.32f) : P(0.42f, 0.34f);
                        p.BeginPath(); p.Arc(at, s * 0.17f, 0, 360); p.Stroke();
                        p.BeginPath(); p.Arc(at, s * 0.075f, 0, 360); p.Fill();
                    }
                    break;
                case "tremor":
                    p.lineWidth = s * 0.1f;
                    p.BeginPath(); p.MoveTo(P(0.05f, -0.75f)); p.LineTo(P(-0.2f, -0.3f)); p.LineTo(P(0.18f, 0f)); p.LineTo(P(-0.16f, 0.32f)); p.LineTo(P(0.05f, 0.78f)); p.Stroke();
                    p.lineWidth = s * 0.07f;
                    p.BeginPath(); p.Arc(c, s * 0.27f, 145, 215); p.Stroke();
                    p.BeginPath(); p.Arc(c, s * 0.4f, 150, 210); p.Stroke();
                    p.BeginPath(); p.Arc(c, s * 0.27f, -35, 35); p.Stroke();
                    p.BeginPath(); p.Arc(c, s * 0.4f, -30, 30); p.Stroke();
                    break;
                case "comet":
                    Star(p, P(-0.3f, 0.32f), s * 0.27f, s * 0.12f, 5);
                    p.BeginPath(); p.MoveTo(P(-0.02f, -0.06f)); p.LineTo(P(0.66f, -0.76f)); p.Stroke();
                    p.BeginPath(); p.MoveTo(P(-0.36f, -0.24f)); p.LineTo(P(0.06f, -0.7f)); p.Stroke();
                    p.BeginPath(); p.MoveTo(P(0.24f, 0.24f)); p.LineTo(P(0.74f, -0.24f)); p.Stroke();
                    break;
                case "stampede":
                    p.BeginPath(); p.MoveTo(P(-0.3f, -0.18f)); p.LineTo(P(0.3f, -0.18f)); p.LineTo(P(0.16f, 0.72f)); p.LineTo(P(-0.16f, 0.72f)); p.ClosePath(); p.Fill();
                    p.lineWidth = s * 0.09f;
                    p.BeginPath(); p.MoveTo(P(-0.18f, -0.22f)); p.BezierCurveTo(P(-0.22f, -0.8f), P(-0.8f, -0.85f), P(-0.76f, -0.3f)); p.Stroke();
                    p.BeginPath(); p.MoveTo(P(0.18f, -0.22f)); p.BezierCurveTo(P(0.22f, -0.8f), P(0.8f, -0.85f), P(0.76f, -0.3f)); p.Stroke();
                    p.BeginPath(); p.MoveTo(P(-0.3f, -0.06f)); p.LineTo(P(-0.66f, 0.12f)); p.MoveTo(P(0.3f, -0.06f)); p.LineTo(P(0.66f, 0.12f)); p.Stroke();
                    p.fillColor = Dark;
                    p.BeginPath(); p.Arc(P(-0.13f, 0.08f), s * 0.035f, 0, 360); p.Fill();
                    p.BeginPath(); p.Arc(P(0.13f, 0.08f), s * 0.035f, 0, 360); p.Fill();
                    break;
                case "wish":
                    p.BeginPath(); p.MoveTo(P(-0.8f, -0.24f)); p.BezierCurveTo(P(-0.8f, -0.88f), P(0.8f, -0.88f), P(0.8f, -0.24f)); p.BezierCurveTo(P(0.8f, 0.24f), P(0.3f, 0.34f), P(0.02f, 0.34f));
                    p.LineTo(P(-0.4f, 0.8f)); p.LineTo(P(-0.34f, 0.28f)); p.BezierCurveTo(P(-0.6f, 0.2f), P(-0.8f, 0.04f), P(-0.8f, -0.24f)); p.ClosePath(); p.Stroke();
                    Star(p, P(0, -0.25f), s * 0.17f, s * 0.075f, 5);
                    break;
                case "paper":
                    p.BeginPath(); p.MoveTo(P(-0.6f, -0.78f)); p.LineTo(P(0.6f, -0.78f)); p.LineTo(P(0.6f, 0.78f)); p.LineTo(P(-0.6f, 0.78f)); p.ClosePath(); p.Stroke();
                    p.BeginPath(); p.MoveTo(P(-0.36f, -0.46f)); p.LineTo(P(0.36f, -0.46f)); p.Stroke();
                    p.BeginPath(); p.MoveTo(P(-0.38f, -0.18f)); p.LineTo(P(0.04f, -0.18f)); p.LineTo(P(0.04f, 0.2f)); p.LineTo(P(-0.38f, 0.2f)); p.ClosePath(); p.Fill();
                    for (int i = 0; i < 2; i++) { p.BeginPath(); p.MoveTo(P(0.2f, -0.12f + i * 0.26f)); p.LineTo(P(0.38f, -0.12f + i * 0.26f)); p.Stroke(); }
                    p.BeginPath(); p.MoveTo(P(-0.36f, 0.48f)); p.LineTo(P(0.36f, 0.48f)); p.Stroke();
                    break;
                case "moon":
                    p.BeginPath(); p.MoveTo(P(0.22f, -0.78f)); p.BezierCurveTo(P(-0.98f, -0.66f), P(-0.98f, 0.7f), P(0.3f, 0.78f)); p.BezierCurveTo(P(-0.3f, 0.4f), P(-0.32f, -0.36f), P(0.22f, -0.78f)); p.ClosePath(); p.Fill();
                    Star(p, P(0.48f, -0.16f), s * 0.12f, s * 0.05f, 4);
                    break;
                case "gift":
                    p.BeginPath(); p.MoveTo(P(-0.58f, 0.02f)); p.LineTo(P(0.58f, 0.02f)); p.LineTo(P(0.58f, 0.78f)); p.LineTo(P(-0.58f, 0.78f)); p.ClosePath(); p.Fill();
                    p.BeginPath(); p.MoveTo(P(-0.72f, -0.32f)); p.LineTo(P(0.72f, -0.32f)); p.LineTo(P(0.72f, -0.06f)); p.LineTo(P(-0.72f, -0.06f)); p.ClosePath(); p.Fill();
                    p.BeginPath(); p.MoveTo(P(0, -0.34f)); p.BezierCurveTo(P(-0.62f, -0.44f), P(-0.4f, -0.98f), P(0, -0.34f)); p.BezierCurveTo(P(0.4f, -0.98f), P(0.62f, -0.44f), P(0, -0.34f)); p.Stroke();
                    p.strokeColor = Dark; p.lineWidth = s * 0.1f;
                    p.BeginPath(); p.MoveTo(P(0, -0.26f)); p.LineTo(P(0, 0.72f)); p.Stroke();
                    break;
                case "arrow":
                    p.BeginPath(); p.MoveTo(P(-0.24f, -0.82f)); p.LineTo(P(0.24f, -0.82f)); p.LineTo(P(0.24f, -0.02f)); p.LineTo(P(0.64f, -0.02f)); p.LineTo(P(0, 0.76f)); p.LineTo(P(-0.64f, -0.02f)); p.LineTo(P(-0.24f, -0.02f)); p.ClosePath();
                    p.strokeColor = Dark; p.lineWidth = s * 0.13f; p.Stroke(); p.Fill();
                    break;
                case "dotEmpty":
                    p.BeginPath(); p.Arc(c, s * 0.3f, 0, 360); p.Stroke();
                    break;
            }
        }

        static void Tri(Painter2D p, Vector2 a, Vector2 b, Vector2 c)
        {
            p.BeginPath(); p.MoveTo(a); p.LineTo(b); p.LineTo(c); p.ClosePath(); p.Fill();
        }

        static void Star(Painter2D p, Vector2 c, float outer, float inner, int points)
        {
            p.BeginPath();
            for (int i = 0; i < points * 2; i++)
            {
                float a = -Mathf.PI / 2 + i * Mathf.PI / points;
                float r = i % 2 == 0 ? outer : inner;
                var v = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
                if (i == 0) p.MoveTo(v); else p.LineTo(v);
            }
            p.ClosePath(); p.Fill();
        }
    }
}
