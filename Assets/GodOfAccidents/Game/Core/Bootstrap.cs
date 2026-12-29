using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

namespace GOA.Game
{
    /// <summary>Builds the entire game at runtime from a single object in an otherwise empty scene.</summary>
    public sealed class Bootstrap : MonoBehaviour
    {
        public static Bootstrap Instance { get; private set; }
        public GameSession Session { get; private set; }
        public CameraRig Rig { get; private set; }
        public WorldView View { get; private set; }
        public UIRoot UI { get; private set; }
        public ServicesHub Services { get; private set; }
        Volume _volume;
        Transform _weatherAnchor;
        DepthOfField _dof;
        ColorAdjustments _ca;
        WhiteBalance _wb;
        Vignette _vig;
        Vector4 _grade = new Vector4(6, 22, 16, -0.1f); // temperature, saturation, contrast, exposure
        Color _filter = Color.white;
        float _dramaPulse;
        /// <summary>What the night adds to the picture: temperature, saturation, contrast, exposure.</summary>
        public static Vector4 NightGrade = new Vector4(-14, -10, 4, 0.05f);

        static double _marked;
        /// <summary>What the start spent its time on, in milliseconds ("startup" among the dev commands).</summary>
        public static string Startup { get; private set; } = "";
        public static void Mark(string what)
        {
            double now = Time.realtimeSinceStartupAsDouble;
            Startup += $"{what} {(now - _marked) * 1000:0}  ";
            _marked = now;
        }
        int _pictures;

        void Awake()
        {
            Instance = this;
            Startup = ""; _marked = 0; Mark("engine");
            Application.targetFrameRate = Application.isMobilePlatform ? 60 : -1;
            QualitySettings.vSyncCount = Application.isMobilePlatform ? 0 : 1;
            Benchmark.MaybeStart(gameObject);
            Showcase.MaybeStart(gameObject);
        }

        void Start()
        {
            Mark("scene");
            Services = new ServicesHub(GameSettings.AnalyticsConsent);
            Mark("services");

            var es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
            es.AddComponent<InputSystemUIInputModule>();

            var rigGo = new GameObject("CameraRig");
            Rig = rigGo.AddComponent<CameraRig>();
            Rig.Init();
            var camData = Rig.Cam.GetUniversalAdditionalCameraData();
            camData.renderPostProcessing = true;
            camData.requiresDepthTexture = true;
            camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            camData.antialiasingQuality = AntialiasingQuality.Medium;
            BuildPostFx();
            Mark("camera");

            var worldGo = new GameObject("World");
            View = worldGo.AddComponent<WorldView>();
            var atmo = new GameObject("Atmosphere").AddComponent<Atmosphere>();
            _weatherAnchor = new GameObject("WeatherAnchor").transform;
            atmo.Init(_weatherAnchor);
            View.Atmosphere = atmo;
            Mark("sky");

            var sessionGo = new GameObject("Session");
            Session = sessionGo.AddComponent<GameSession>();
            Session.View = View;
            Session.Rig = Rig;
            Session.Services = Services;

            var bootWorld = new GOA.Sim.World(2026, GOA.Sim.ScenarioDef.Sandbox);
            Mark("a world");
            View.Init(bootWorld, GameSettings.QualityScale);
            Mark("rest of the view");

            var audio = new GameObject("Audio").AddComponent<AudioDirector>();
            audio.Session = Session; audio.Rig = Rig;
            audio.Init();
            Mark("sounds");
            View.OnFlutter += p => audio.At("flutter", p, 0.55f, 0.08f);
            atmo.OnThunder += p => audio.At("thunder", p == Vector3.zero ? Rig.Target + Vector3.up * 40 : p, p == Vector3.zero ? 0.5f : 1f);

            var pcGo = new GameObject("Powers");
            var pc = pcGo.AddComponent<PowerController>();
            pc.Session = Session; pc.Rig = Rig; pc.View = View;
            pc.Init();

            var hand = new GameObject("Hand").AddComponent<Hand>();
            hand.Session = Session; hand.Rig = Rig; hand.View = View; hand.Powers = pc; hand.Audio = audio;
            pc.Hand = Session.Hand = hand;
            hand.OnTaken += Session.Took;
            View.Loose = hand.BodyOf; View.DrawLoose = hand.Draw;
            ToyView.Dong = (p, hard) => audio.At("dong", p, 0.3f + 0.6f * hard, 0.01f);

            var uiGo = new GameObject("UI");
            UI = uiGo.AddComponent<UIRoot>();
            var ps = Resources.Load<PanelSettings>("UI/GOA_PanelSettings");
            if (ps == null)
            {
                ps = ScriptableObject.CreateInstance<PanelSettings>();
                ps.themeStyleSheet = Resources.Load<ThemeStyleSheet>("UI/GOA_Theme");
                ps.scaleMode = PanelScaleMode.ScaleWithScreenSize;
                ps.referenceResolution = new Vector2Int(1280, 720);
                ps.match = 0.5f;
            }
            ps = Instantiate(ps); // a copy: the layout changes its numbers while the game runs, and the asset should stay as it is
            Mark("powers");
            Session.StartMenu();
            Mark("title world");
            Session.OnDrama += _ => _dramaPulse = 1f;
            UI.Init(Session, pc, Rig, Services, audio, ps);
            Rig.IsOverUI = UI.IsOverUI;
            Rig.GestureCaptured = () => pc.Captured;
            pc.IsOverUI = UI.IsOverUI;
            pc.PressBeganOnUI = () => UI.PressBeganOnUI;
            Rig.IsOverUI = p => UI.IsOverUI(p) || UI.PressBeganOnUI;
            Rig.CameraFloor = View.CameraFloor;
            Rig.RoofAt = View.RoofAt;
            Rig.TreeAt = p => View.Foliage.CrownAt(p);
            ApplyQuality();
            Mark("pages");
        }

        void BuildPostFx()
        {
            var go = new GameObject("PostFX");
            _volume = go.AddComponent<Volume>();
            _volume.isGlobal = true;
            _volume.priority = 10;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1.05f); bloom.intensity.Override(0.4f); bloom.scatter.Override(0.6f);
            var tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.ACES);
            var ca = _ca = profile.Add<ColorAdjustments>(true);
            ca.postExposure.Override(-0.1f); ca.saturation.Override(22f); ca.contrast.Override(16f);
            var wb = _wb = profile.Add<WhiteBalance>(true);
            wb.temperature.Override(6f);
            var vig = _vig = profile.Add<Vignette>(true);
            vig.intensity.Override(0.24f); vig.smoothness.Override(0.5f);
            _dof = profile.Add<DepthOfField>(true);
            _dof.mode.Override(DepthOfFieldMode.Bokeh);
            _dof.focusDistance.Override(90f); _dof.focalLength.Override(160f); _dof.aperture.Override(5.6f);
            _volume.sharedProfile = profile;
        }

        void LateUpdate()
        {
            if (_pictures < 4) Mark(_pictures++ == 0 ? "first look at everything" : "picture " + (_pictures - 1));
            if (Rig == null) return;
            if (_weatherAnchor) _weatherAnchor.position = Rig.Target;
            Grade();
            if (_dof == null) return;
            // a tilt-shift miniature effect: focus on the camera's target, more pronounced when zoomed out
            float d = Vector3.Distance(Rig.Cam.transform.position, Rig.Target);
            _dof.focusDistance.value = d;
            _dof.focalLength.value = Mathf.Lerp(70, 230, Mathf.InverseLerp(15, 300, d));
            _dof.aperture.value = Mathf.Lerp(8f, 4.5f, Mathf.InverseLerp(15, 300, d));
        }

        /// <summary>Colour grading that follows the season and the hour: warm golden hours, cool blue nights, rich autumns, crisp winters.</summary>
        void Grade()
        {
            if (_ca == null || _wb == null || Session == null || View == null || View.Atmosphere == null) return;
            long t = (long)Session.DisplayTime;
            var season = GOA.Sim.SimTime.SeasonOf(t);
            float night = View.Atmosphere.Night;
            float sun = View.Atmosphere.SunElevation;               // degrees above the horizon
            float golden = (1 - night) * Mathf.Clamp01(1 - Mathf.Abs(sun - 8f) / 14f);
            // season baselines: temperature, saturation, contrast, exposure, colour filter
            Vector4 g; Color f;
            switch (season)
            {
                case GOA.Sim.Season.Spring: g = new Vector4(3, 24, 19, -0.16f); f = new Color(0.98f, 1.02f, 0.97f); break;
                case GOA.Sim.Season.Summer: g = new Vector4(9, 28, 21, -0.18f); f = new Color(1.02f, 1.0f, 0.95f); break;
                case GOA.Sim.Season.Autumn: g = new Vector4(15, 32, 22, -0.15f); f = new Color(1.05f, 0.96f, 0.86f); break;
                default: g = new Vector4(-9, 8, 17, -0.08f); f = new Color(0.93f, 0.98f, 1.06f); break;
            }
            g += new Vector4(16, 10, 2, 0.12f) * golden * Mathf.Lerp(0.3f, 1, Atmosphere.Evening(t));   // golden hour glows
            // high sun washes colour out: push saturation and contrast and pull exposure down around midday
            float noon = (1 - night) * Mathf.Clamp01((sun - 22f) / 28f);
            g += new Vector4(-2, 6, 8, -0.14f) * noon;
            g += NightGrade * night;                                 // moonlit blue
            f = Color.Lerp(f, new Color(0.88f, 0.94f, 1.08f), night * 0.6f);
            float k = 1 - Mathf.Exp(-Time.unscaledDeltaTime * 1.5f);
            _grade = Vector4.Lerp(_grade, g, k);
            _filter = Color.Lerp(_filter, f, k);
            _wb.temperature.value = _grade.x;
            _ca.saturation.value = _grade.y;
            _ca.contrast.value = _grade.z;
            _ca.postExposure.value = _grade.w;
            _ca.colorFilter.Override(_filter);
            _dramaPulse = Mathf.MoveTowards(_dramaPulse, 0, Time.unscaledDeltaTime * 0.4f);
            if (_vig != null) _vig.intensity.value = 0.22f + night * 0.12f + _dramaPulse * 0.2f;
        }

        public static void ApplyQuality()
        {
            int q = GameSettings.Quality;
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                urp.shadowDistance = q == 0 ? 120 : q == 1 ? 180 : 260;
                urp.shadowCascadeCount = q == 0 ? 1 : q == 1 ? 2 : 4;
                urp.renderScale = q == 0 ? 0.8f : 1f;
                urp.msaaSampleCount = q == 2 ? 4 : 1;
                urp.supportsCameraDepthTexture = true;
            }
            var b = Instance;
            if (b == null) return;
            if (b._dof != null) b._dof.active = q == 2;
            // anti-aliasing follows quality: none on Low, SMAA on Medium, MSAA x4 on High
            if (b.Rig != null && b.Rig.Cam != null)
            {
                var cd = b.Rig.Cam.GetUniversalAdditionalCameraData();
                cd.antialiasing = q == 1 ? AntialiasingMode.SubpixelMorphologicalAntiAliasing : AntialiasingMode.None;
                cd.antialiasingQuality = AntialiasingQuality.Medium;
            }
            if (b.View != null) b.View.SetQuality(GameSettings.QualityScale);
        }

        /// <summary>Entry point for page-side test commands (see DevTools.Run).</summary>
        public void Dev(string cmd)
        {
            // (web builds have no null checks: a command that comes too early would read garbage instead of failing)
            if (UI == null) { Debug.Log("[GOA dev] not there yet: " + cmd); return; }
            DevTools.Run(cmd);
        }

        /// <summary>The web page is being closed, reloaded or put away. (Apps are told by the system itself.)</summary>
        public void Leaving() { if (Session != null) Session.Leaving(); }
        public void PutAway() { if (Session != null) Session.Away = true; }
        public void TakenUp() { if (Session != null) Session.Away = false; }

        /// <summary>Safe-area insets from the web page ("left,top,right,bottom" in canvas pixels): notches, rounded corners.</summary>
        public void SafeArea(string csv)
        {
            var p = csv.Split(',');
            if (p.Length < 4) return;
            float F(int i) => float.TryParse(p[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0;
            UI?.SetSafeInsets(new Vector4(F(0), F(1), F(2), F(3)), p.Length >= 5 ? F(4) / 100f : 0f);
        }

        void OnApplicationQuit() => Services?.Shutdown();
    }
}
