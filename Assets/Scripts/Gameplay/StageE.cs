using System.Collections.Generic;
using UnityEngine;
namespace ApexLean.Gameplay
{
    /// Stage E performance: adaptive render resolution (DPR scaling,
    /// HD textures untouched) + quality tiers for iPhone 13 WebGL.
    /// AUTO measures real frame time and steps tier down/up with
    /// hysteresis; manual override TINGGI/SEIMBANG/HEMAT in menu+pause.
    /// Tier changes: render scale, shadow distance/cascades/resolution,
    /// rain/spray particle rates, scenery distance culling, far clip.
    public static class PerfConfig
    {
        public static readonly string[] Names = { "AUTO", "TINGGI", "SEIMBANG", "HEMAT" };
        public static int ModeIdx; // 0 AUTO (default), 1..3 manual
        static bool _loaded;
        public static void Load()
        {
            if (_loaded) return; _loaded = true;
            ModeIdx = Mathf.Clamp(PlayerPrefs.GetInt("perf_mode", 0), 0, 3);
        }
        public static void Save()
        {
            PlayerPrefs.SetInt("perf_mode", ModeIdx); PlayerPrefs.Save();
            Debug.Log("[ApexLean] perf mode=" + Names[ModeIdx]);
        }
        public static void Reload() { _loaded = false; Load(); }
        /// Manual mode -> fixed tier (AUTO handled by PerfManager).
        public static int ManualTier { get { return Mathf.Clamp(ModeIdx - 1, 0, 2); } }
    }

    public sealed class PerfManager : MonoBehaviour
    {
        public struct TierDef
        {
            public string Name; public float Scale, ShadowDist, RainRate, SprayRate, CullDist, FarClip;
            public int Cascades; public ShadowResolution ShadowRes;
        }
        public static readonly TierDef[] Tiers =
        {
            new TierDef { Name = "TINGGI",   Scale = 1.00f, ShadowDist = 165f, Cascades = 4,
                ShadowRes = ShadowResolution.VeryHigh,   RainRate = 850f, SprayRate = 160f, CullDist = 950f, FarClip = 1400f },
            new TierDef { Name = "SEIMBANG", Scale = 0.85f, ShadowDist = 95f,  Cascades = 2,
                ShadowRes = ShadowResolution.Medium, RainRate = 600f, SprayRate = 110f, CullDist = 680f, FarClip = 1180f },
            new TierDef { Name = "HEMAT",    Scale = 0.68f, ShadowDist = 65f,  Cascades = 1,
                ShadowRes = ShadowResolution.Low,    RainRate = 380f, SprayRate = 70f,  CullDist = 470f, FarClip = 950f },
            new TierDef { Name = "DARURAT",  Scale = 0.55f, ShadowDist = 45f,  Cascades = 1,
                ShadowRes = ShadowResolution.Low,    RainRate = 240f, SprayRate = 45f,  CullDist = 350f, FarClip = 800f },
        };
        /// Pure adaptation rule (unit-tested headless): step down when
        /// sustained frame time is over budget, step up only after two
        /// consecutive fast evaluations (hysteresis, no oscillation).
        public static int AdaptTier(int tier, float emaMs, int fastStreak, out int newFastStreak)
        {
            newFastStreak = 0;
            if (emaMs > 30f) return Mathf.Min(tier + 1, Tiers.Length - 1); // quality first, lag ok (user)
            if (emaMs < 16f)
            {
                newFastStreak = fastStreak + 1;
                if (newFastStreak >= 2) { newFastStreak = 0; return Mathf.Max(tier - 1, 0); }
            }
            return tier;
        }

        public Camera Cam; public Light Sun;
        public ParticleSystem Rain, Spray;
        public RaceManager Race;
        public int Tier { get; private set; }
        public float EmaMs { get; private set; }
        public float SprayRate { get { return Tiers[Tier].SprayRate; } }
        int _baseW, _baseH, _fastStreak, _frames;
        float _warmup, _evalTimer, _cullTimer, _minMs = 999f, _maxMs;
        readonly float[] _ring = new float[240]; int _ringN, _ringI;
        readonly List<Renderer> _cullables = new List<Renderer>();
        readonly List<Vector3> _cullPos = new List<Vector3>();
        Transform _cullRoot;
        public int CullTotal { get { return _cullables.Count; } }
        public int CullHidden { get; private set; }

        public void Init()
        {
            PerfConfig.Load();
            // Cap the drawing buffer: iPhone 13 DPR 3 would render
            // 2532x1170 for a 844x390 CSS canvas. Base = DPR<=2 width,
            // tier scale multiplies from there. Textures stay HD.
            _baseW = Screen.width; _baseH = Screen.height;
            if (_baseW > 1920)
            {
                float f = 1920f / _baseW;
                _baseW = 1920; _baseH = Mathf.RoundToInt(_baseH * f);
            }
            Tier = PerfConfig.ModeIdx == 0 ? 0 : PerfConfig.ManualTier;
            _warmup = 3f; // ignore load hitches in first adaptation
            ApplyTier(Tier, true);
            Debug.Log("[ApexLean] perf init mode=" + PerfConfig.Names[PerfConfig.ModeIdx]
                + " tier=" + Tiers[Tier].Name + " base=" + _baseW + "x" + _baseH
                + " screen=" + Screen.width + "x" + Screen.height);
        }

        /// Called when the player cycles the GRAFIK setting.
        public void ApplyMode()
        {
            _fastStreak = 0; _evalTimer = 0f; _warmup = 1.5f;
            ApplyTier(PerfConfig.ModeIdx == 0 ? Tier : PerfConfig.ManualTier, false);
        }

        void ApplyTier(int tier, bool force)
        {
            if (!force && tier == Tier && _frames > 0) { ApplySettings(); return; }
            Tier = Mathf.Clamp(tier, 0, Tiers.Length - 1);
            ApplySettings();
            int w = Mathf.Max(320, Mathf.RoundToInt(_baseW * Tiers[Tier].Scale));
            int h = Mathf.Max(180, Mathf.RoundToInt(_baseH * Tiers[Tier].Scale));
            // Zoom-fix 2026-12-27: JANGAN Screen.SetResolution di WebGL.
            // Tier AUTO turun tengah race -> canvas DOM ikut resize ->
            // tampilan tiba-tiba zoom/crop tanpa input. Dynamic
            // resolution buffer saja: aspect/layout tidak berubah.
            ScalableBufferManager.ResizeBuffers(Tiers[Tier].Scale, Tiers[Tier].Scale);
            Debug.Log("[ApexLean] perf tier=" + Tiers[Tier].Name
                + " scale=" + Tiers[Tier].Scale.ToString("0.00")
                + " render=" + w + "x" + h
                + " shadowDist=" + Tiers[Tier].ShadowDist.ToString("0")
                + " cascades=" + Tiers[Tier].Cascades
                + " shadowRes=" + Tiers[Tier].ShadowRes
                + " rain=" + Tiers[Tier].RainRate.ToString("0")
                + " cull=" + Tiers[Tier].CullDist.ToString("0") + "m"
                + " emaMs=" + EmaMs.ToString("0.0"));
        }
        void ApplySettings()
        {
            var t = Tiers[Tier];
            QualitySettings.shadowDistance = t.ShadowDist;
            QualitySettings.shadowCascades = t.Cascades;
            QualitySettings.shadowResolution = t.ShadowRes;
            if (Cam != null) Cam.farClipPlane = t.FarClip;
            if (Rain != null) { var em = Rain.emission; em.rateOverTime = t.RainRate; }
            _cullTimer = 0f; // re-cull with new distance next frame
        }

        /// Register scenery renderers eligible for distance culling:
        /// small/medium props only (boards, trees merged chunks, posts).
        /// Ground/sky/sea/hills/ribbons stay (huge bounds, always visible).
        public void RegisterScenery(Transform root)
        {
            _cullables.Clear(); _cullPos.Clear(); _cullRoot = root; CullHidden = 0;
            if (root == null) return;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                Vector3 s = r.bounds.size;
                if (s.x > 220f || s.z > 220f) continue;      // ground/sky/sea/ribbons/hills
                if (r.gameObject.name.Contains("Sky") || r.gameObject.name.Contains("Sun")
                    || r.gameObject.name.Contains("Halo")) continue;
                _cullables.Add(r); _cullPos.Add(r.bounds.center);
            }
            Debug.Log("[ApexLean] perf scenery cullables=" + _cullables.Count
                + " root=" + root.name);
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f) return;
            float ms = Mathf.Min(dt, 0.5f) * 1000f; // clamp hitches, still adapt
            _frames++;
            EmaMs = _frames == 1 ? ms : EmaMs + (ms - EmaMs) * 0.05f;
            _ring[_ringI] = ms; _ringI = (_ringI + 1) % _ring.Length;
            if (_ringN < _ring.Length) _ringN++;
            if (Time.timeScale > 0f)
            {
                _minMs = Mathf.Min(_minMs, ms); _maxMs = Mathf.Max(_maxMs, ms);
            }
            // adaptive tier (AUTO only, not while QA-frozen/paused)
            if (PerfConfig.ModeIdx == 0 && Time.timeScale > 0f
                && Race != null && Race.RaceState != RaceManager.State.Paused)
            {
                if (_warmup > 0f) _warmup -= dt;
                else
                {
                    _evalTimer += dt;
                    if (_evalTimer >= 2f)
                    {
                        _evalTimer = 0f;
                        int streak;
                        int next = AdaptTier(Tier, EmaMs, _fastStreak, out streak);
                        _fastStreak = streak;
                        if (next != Tier) ApplyTier(next, false);
                    }
                }
            }
            // scenery distance culling, 2 Hz, zero alloc after register
            _cullTimer -= dt;
            if (_cullTimer <= 0f && _cullRoot != null && Race != null)
            {
                _cullTimer = 0.5f;
                Vector3 p = new Vector3(Race.Player.X, Race.Player.Y, Race.Player.Z);
                float cd = Tiers[Tier].CullDist, cd2 = cd * cd;
                int hidden = 0;
                for (int i = 0; i < _cullables.Count; i++)
                {
                    var r = _cullables[i];
                    if (r == null) continue;
                    float dx = _cullPos[i].x - p.x, dz = _cullPos[i].z - p.z;
                    bool vis = dx * dx + dz * dz <= cd2;
                    if (r.enabled != vis) r.enabled = vis;
                    if (!vis) hidden++;
                }
                CullHidden = hidden;
            }
        }

        public float P95Ms()
        {
            if (_ringN == 0) return 0f;
            var copy = new float[_ringN];
            System.Array.Copy(_ring, copy, _ringN);
            System.Array.Sort(copy);
            return copy[Mathf.Min(_ringN - 1, (int)(_ringN * 0.95f))];
        }
        public string QaState()
        {
            return "perf mode=" + PerfConfig.Names[PerfConfig.ModeIdx]
                + " tier=" + Tiers[Tier].Name
                + " scale=" + Tiers[Tier].Scale.ToString("0.00")
                + " render=" + Screen.width + "x" + Screen.height
                + " emaMs=" + EmaMs.ToString("0.0")
                + " p95Ms=" + P95Ms().ToString("0.0")
                + " fps=" + (EmaMs > 0f ? (1000f / EmaMs).ToString("0") : "-")
                + " shadowDist=" + QualitySettings.shadowDistance.ToString("0")
                + " cascades=" + QualitySettings.shadowCascades
                + " cullHidden=" + CullHidden + "/" + CullTotal;
        }
    }
}
