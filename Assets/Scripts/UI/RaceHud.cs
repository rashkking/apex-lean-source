using UnityEngine;
using ApexLean.Gameplay;
namespace ApexLean.UI
{
    /// Broadcast-style race HUD + Stage B screens: mode-select menu,
    /// setup, countdown lights, live tower (11), lap/sector timing,
    /// pause+settings, results. Tap dispatch is state-driven from
    /// Update() (touch began / mouse down), rects stored while drawing;
    /// SimulateTap() is the headless QA hook for the same code path.
    /// Landscape only, big touch targets, bike never covered.
    public sealed class RaceHud : MonoBehaviour
    {
        public RaceManager Race;
        public Texture2D PrivateBg;
        public bool QaHideHud; // hero model capture: no overlay // private personal build only: full-bleed menu image from StreamingAssets, absent in public build
        public TouchControls Controls;
        public bool StartRequested, RestartRequested, MenuRequested;
        public enum StartKind { Normal, Quali, Champ }
        public StartKind PendingStart = StartKind.Normal;
        public bool EnvChanged;
        public bool PerfChanged; // Stage E bootstrap reapplies tier             // bootstrap reapplies lighting/weather
        public bool ReplayRequested, ReplayExitRequested;
        public bool ReplayActive, ReplayPlaying = true, ReplayCamTrackside;
        public int ReplaySpeedIdx = 1;      // 0=0.5x 1=1x 2=2x
        public float ReplayTime, ReplayDuration;
        public static readonly float[] ReplaySpeeds = { 0.5f, 1f, 2f };
        public int SelectedMode;        // 0 Quick 1 Race 2 TimeTrial 3 Practice 4 Sprint
        public int SelectedTrack;       // 0 Jerez 1 Pantai Senja 2 Kabut Puncak (Stage F)
        public bool TrackChanged;       // bootstrap switches scenery/track
        public enum MenuScreen { Main, Garage, Stats, Championship, Setup }
        public MenuScreen MenuScr = MenuScreen.Main;
        public float GarageYaw = 2.55f, GarageZoom = 4.6f; // preview orbit
        public int StatsTrack;          // leaderboard track toggle
        public bool AudioOn = true;
        public int CamIdx = 1;          // 0 dekat 1 std 2 jauh
        public static readonly string[] ModeNames =
            { "QUICK RACE 3 LAP", "RACE 5 LAP", "TIME TRIAL 3 LAP", "PRACTICE BEBAS",
              "SPRINT 3 LAP" };
        public void LoadSettings()
        {
            SelectedMode = Mathf.Clamp(PlayerPrefs.GetInt("mode_idx", 0), 0, 4);
            AudioOn = PlayerPrefs.GetInt("audio_on", 1) == 1;
            CamIdx = Mathf.Clamp(PlayerPrefs.GetInt("cam_idx", 1), 0, 2);
            SelectedTrack = Mathf.Clamp(PlayerPrefs.GetInt("track_idx", 0), 0, 2);
            StatsTrack = SelectedTrack;
            GarageConfig.Load();
            EnvConfig.Load(); Difficulty.Load(); PerfConfig.Load();
        }
        void SaveSettings()
        {
            PlayerPrefs.SetInt("mode_idx", SelectedMode);
            PlayerPrefs.SetInt("audio_on", AudioOn ? 1 : 0);
            PlayerPrefs.SetInt("cam_idx", CamIdx);
            PlayerPrefs.SetInt("track_idx", SelectedTrack);
            PlayerPrefs.Save();
        }
        public string QaState()
        {
            return "hud screen=" + MenuScr + " track=" + ProgressStore.TrackNames[SelectedTrack]
                + " mode=" + ModeNames[SelectedMode] + " audio=" + AudioOn
                + " garage=livery" + GarageConfig.Livery + "/suit" + GarageConfig.Suit
                + "/helmet" + GarageConfig.Helmet + "/num" + GarageConfig.Number
                + " cam=" + CamIdx + " env=" + EnvConfig.Label
                + " difficulty=" + Difficulty.Names[Difficulty.Idx]
                + " champ=" + (ChampStore.Active ? "R" + (ChampStore.NextRound + 1) + "/6 pts" + ChampStore.Points("YOU") : "off")
                + " perf=" + PerfConfig.Names[PerfConfig.ModeIdx]
                + " replay=" + ReplayActive + " setup TCS" + Race.Player.Setup.Tcs
                + " AW" + Race.Player.Setup.Aw + " EBS" + Race.Player.Setup.Ebs
                + " PWR" + Race.Player.Setup.Pwr;
        }
        // ---- persisted bike setup (assists really change physics) ----
        public static void LoadSetup(ApexLean.Core.BikeSetup s)
        {
            s.Tcs = PlayerPrefs.GetInt("setup_tcs", s.Tcs);
            s.Aw = PlayerPrefs.GetInt("setup_aw", s.Aw);
            s.Ebs = PlayerPrefs.GetInt("setup_ebs", s.Ebs);
            s.Pwr = PlayerPrefs.GetInt("setup_pwr", s.Pwr);
            s.Gearing = PlayerPrefs.GetInt("setup_gear", s.Gearing);
            s.BrakeBalance = PlayerPrefs.GetFloat("setup_brake", s.BrakeBalance);
            s.SteerSensitivity = PlayerPrefs.GetFloat("setup_steer", s.SteerSensitivity);
            s.AutoGear = PlayerPrefs.GetInt("setup_auto", s.AutoGear ? 1 : 0) == 1;
            s.ClampAll();
        }
        static void SaveSetup(ApexLean.Core.BikeSetup s)
        {
            PlayerPrefs.SetInt("setup_tcs", s.Tcs); PlayerPrefs.SetInt("setup_aw", s.Aw);
            PlayerPrefs.SetInt("setup_ebs", s.Ebs); PlayerPrefs.SetInt("setup_pwr", s.Pwr);
            PlayerPrefs.SetInt("setup_gear", s.Gearing);
            PlayerPrefs.SetFloat("setup_brake", s.BrakeBalance);
            PlayerPrefs.SetFloat("setup_steer", s.SteerSensitivity);
            PlayerPrefs.SetInt("setup_auto", s.AutoGear ? 1 : 0);
            PlayerPrefs.Save();
        }
        GUIStyle _big, _mid, _small, _gear, _btn, _btnSmall, _title, _title2, _touch, _shadow;
        GUIStyle _nav, _navSel, _kicker, _card, _cardSub, _raceBtn, _titleL;
        Texture2D _white, _round, _dot, _panel, _gradL, _gradB;
        float _gs, _ox, _oy;
        float _shiftFlash;

        void EnsureStyles()
        {
            if (_big != null) return;
            _big = new GUIStyle(GUI.skin.label) { fontSize = 42, fontStyle = FontStyle.BoldAndItalic, normal = { textColor = Color.white } };
            _gear = new GUIStyle(GUI.skin.label) { fontSize = 72, fontStyle = FontStyle.BoldAndItalic, alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };
            _mid = new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold, normal = { textColor = Color.white } };
            _small = new GUIStyle(GUI.skin.label) { fontSize = 16, normal = { textColor = new Color(0.9f, 0.93f, 1f) } };
            _title = new GUIStyle(GUI.skin.label) { fontSize = 60, fontStyle = FontStyle.BoldAndItalic, alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };
            _btn = new GUIStyle(GUI.skin.label) { fontSize = 28, fontStyle = FontStyle.BoldAndItalic, alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };
            _btnSmall = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.BoldAndItalic, alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };
            _touch = new GUIStyle(GUI.skin.label) { fontSize = 25, fontStyle = FontStyle.BoldAndItalic, alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(1f, 1f, 1f, 0.92f) } };
            _title2 = new GUIStyle(GUI.skin.label) { fontSize = 42, fontStyle = FontStyle.BoldAndItalic, alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };
            _titleL = new GUIStyle(GUI.skin.label) { fontSize = 84, wordWrap = false, fontStyle = FontStyle.BoldAndItalic, alignment = TextAnchor.MiddleLeft, normal = { textColor = Color.white } };
            _nav = new GUIStyle(GUI.skin.label) { fontSize = 23, wordWrap = false, fontStyle = FontStyle.BoldAndItalic, alignment = TextAnchor.MiddleLeft, normal = { textColor = new Color(0.88f,0.91f,0.97f) } };
            _navSel = new GUIStyle(_nav) { fontSize = 31, normal = { textColor = Color.white } };
            _kicker = new GUIStyle(GUI.skin.label) { fontSize = 17, fontStyle = FontStyle.Bold, normal = { textColor = new Color(1f,0.42f,0.42f) } };
            _card = new GUIStyle(GUI.skin.label) { fontSize = 29, wordWrap = false, fontStyle = FontStyle.BoldAndItalic, alignment = TextAnchor.MiddleLeft, normal = { textColor = Color.white } };
            _cardSub = new GUIStyle(GUI.skin.label) { fontSize = 16, wordWrap = false, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft, normal = { textColor = new Color(0.78f,0.84f,0.94f) } };
            _raceBtn = new GUIStyle(GUI.skin.label) { fontSize = 40, fontStyle = FontStyle.BoldAndItalic, alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };
            _white = new Texture2D(1, 1); _white.SetPixel(0, 0, Color.white); _white.Apply();
            _gradL = GradTex(true); _gradB = GradTex(false);
            _round = RoundedTex(96, 15);
            _panel = RoundedTex(256, 20);
            _dot = DotTex(48);
        }
        static Texture2D GradTex(bool horizontal)
        {
            var t = new Texture2D(128, 128, TextureFormat.RGBA32, false);
            for (int y = 0; y < 128; y++) for (int x = 0; x < 128; x++)
            {
                float f = horizontal ? 1f - x / 127f : y / 127f;
                t.SetPixel(x, y, new Color(0.01f, 0.02f, 0.05f, Mathf.Pow(f, 2.4f)));
            }
            t.Apply(); return t;
        }
        static Texture2D RoundedTex(int size, float radius)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
            {
                float dx = Mathf.Max(radius - x, x - (size - 1 - radius), 0f);
                float dy = Mathf.Max(radius - y, y - (size - 1 - radius), 0f);
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                t.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(radius - d + 0.5f)));
            }
            t.Apply(); return t;
        }
        static Texture2D DotTex(int size)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false);
            float c = (size - 1) / 2f;
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
            {
                float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / c;
                t.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01((1f - d) * 6f)));
            }
            t.Apply(); return t;
        }
        /// Broadcast glass panel: translucent navy, red accent bar,
        /// top highlight. Scene stays visible behind HUD (bright game,
        /// HUD must not wall off the track like Stage E solid boxes).
        void Panel(Rect r, float alpha)
        {
            Color old = GUI.color;
            GUI.color = new Color(0.03f, 0.06f, 0.13f, Mathf.Clamp(alpha, 0.52f, 0.80f));
            GUI.DrawTexture(r, _panel);
            GUI.color = new Color(1f, 1f, 1f, 0.20f);
            GUI.DrawTexture(new Rect(r.x + 10, r.y + 2, r.width - 20, 2), _white);
            GUI.color = new Color(0.92f, 0.10f, 0.12f, 0.95f);
            GUI.DrawTexture(new Rect(r.x, r.y + 8, 4, r.height - 16), _white);
            GUI.color = old;
        }
        Rect ToDesign(Rect real)
        {
            return new Rect((real.x - _ox) / _gs, (real.y - _oy) / _gs,
                real.width / _gs, real.height / _gs);
        }
        void TouchButton(Rect real, string label, Color tint, bool active)
        {
            Rect r = ToDesign(real);
            Color old = GUI.color;
            GUI.color = new Color(tint.r, tint.g, tint.b, active ? 0.92f : 0.58f);
            GUI.DrawTexture(r, _panel);
            GUI.color = new Color(1f, 1f, 1f, active ? 0.55f : 0.28f);
            GUI.DrawTexture(new Rect(r.x + 8, r.y + 3, r.width - 16, 3), _white);
            GUI.color = old;
            GUI.Label(r, label, _touch);
        }
        void Bar(Rect r, float frac, Color c)
        {
            Color old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, 0.18f); GUI.DrawTexture(r, _white);
            GUI.color = c; GUI.DrawTexture(new Rect(r.x, r.y, r.width * Mathf.Clamp01(frac), r.height), _white);
            GUI.color = old;
        }

        readonly Rect[] _modeRects = new Rect[4];
        readonly Rect[] _settingRows = new Rect[4]; // Stage E +GRAFIK
        readonly Rect[] _menuSettingRows = new Rect[3]; // Stage E +GRAFIK
        Rect _startRect, _restartRect, _menuRect, _pauseRect, _resetRect;
        Rect _resumeRect, _pauseRestartRect, _quitRect;
        readonly Rect[] _trackRects = new Rect[3];
        Rect _sprintRect;
        Rect _garageRect, _statsRect, _backRect, _setupBtnRect;
        readonly Rect[] _liveryRects = new Rect[8];
        readonly Rect[] _suitRects = new Rect[6];
        readonly Rect[] _helmetRects = new Rect[6];
        readonly Rect[] _numberRects = new Rect[6];
        readonly Rect[] _statsTrackRects = new Rect[3];
        Rect _champRect, _qualiRect, _champPrimaryRect, _champResetRect;
        readonly Rect[] _chipRects = new Rect[3];
        Rect _replayRect, _contextRect;
        readonly Rect[] _replayBtnRects = new Rect[4];
        readonly float[] _towerProg = new float[11], _towerStart = new float[11];
        readonly int[] _towerIdx = new int[11];
        int _mapTrack = -1; float _mapMinX, _mapMaxX, _mapMinZ, _mapMaxZ;

        void Update()
        {
            // tap dispatch: touch began (any finger) or mouse down
            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch t = Input.GetTouch(i);
                if (t.phase == TouchPhase.Began) DispatchTap(ToDesignPoint(t.position));
            }
            if (Input.GetMouseButtonDown(0))
                DispatchTap(ToDesignPoint(Input.mousePosition));
            if (Race.RaceState == RaceManager.State.Menu && MenuScr == MenuScreen.Garage)
            {
                // drag on preview area (left of panel) rotates; pinch/wheel zoom
                if (Input.touchCount == 2)
                {
                    Touch a = Input.GetTouch(0), b = Input.GetTouch(1);
                    float d0 = (a.position - a.deltaPosition - (b.position - b.deltaPosition)).magnitude;
                    float d1 = (a.position - b.position).magnitude;
                    if (d0 > 1f) GarageZoom = Mathf.Clamp(GarageZoom * d0 / Mathf.Max(d1, 1f), 2.6f, 7.5f);
                }
                else if (Input.touchCount == 1)
                {
                    Touch t = Input.GetTouch(0);
                    Vector2 dp = ToDesignPoint(t.position);
                    if (t.phase == TouchPhase.Moved && dp.x < 740f)
                        GarageYaw -= t.deltaPosition.x * 0.008f;
                }
                if (Input.GetMouseButton(0))
                {
                    Vector2 dp = ToDesignPoint(Input.mousePosition);
                    if (dp.x < 740f) GarageYaw -= Input.GetAxis("Mouse X") * 0.14f;
                }
                float wheel = Input.GetAxis("Mouse ScrollWheel");
                if (wheel != 0f) GarageZoom = Mathf.Clamp(GarageZoom - wheel * 3f, 2.6f, 7.5f);
            }
            if (Input.GetKeyDown(KeyCode.P) || Input.GetKeyDown(KeyCode.Escape))
            {
                if (Race.RaceState == RaceManager.State.Racing
                    || Race.RaceState == RaceManager.State.Countdown) Race.SetPaused(true);
                else if (Race.Paused) Race.SetPaused(false);
            }
            if (Input.GetKeyDown(KeyCode.R) && Race.RaceState == RaceManager.State.Racing
                && !Race.Player.Crashed) Race.Respawn(true);
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Space))
            {
                if (Race.RaceState == RaceManager.State.Menu)
                { PendingStart = StartKind.Normal; StartRequested = true; }
                else if (Race.RaceState == RaceManager.State.Finished) RestartRequested = true;
            }
        }
        Vector2 ToDesignPoint(Vector2 screenPos)
        {
            // _gs/_ox/_oy are set every OnGUI; before first draw use raw scale
            float gs = _gs > 0f ? _gs : Mathf.Min(Screen.width / 1280f, Screen.height / 720f);
            float ox = _gs > 0f ? _ox : (Screen.width - 1280f * gs) / 2f;
            float oy = _gs > 0f ? _oy : (Screen.height - 720f * gs) / 2f;
            return new Vector2((screenPos.x - ox) / gs, (Screen.height - screenPos.y - oy) / gs);
        }
        /// QA hook: same dispatch a real tap takes, design coords 1280x720.
        public void SimulateTap(float x, float y)
        {
            Debug.Log("[ApexLean] SimulateTap " + x + "," + y + " state=" + Race.RaceState);
            DispatchTap(new Vector2(x, y));
        }
        public void SimulateTapSetupRow(int row)
        {
            Rect r = _setupRows[Mathf.Clamp(row, 0, _setupRows.Length - 1)];
            SimulateTap(r.center.x, r.center.y);
        }
        void CyclePerf()
        {
            PerfConfig.ModeIdx = (PerfConfig.ModeIdx + 1) % 4;
            PerfConfig.Save(); PerfChanged = true;
        }
        void DispatchTap(Vector2 dp)
        {
            if (ReplayActive)
            {
                if (_replayBtnRects[0].Contains(dp)) ReplayPlaying = !ReplayPlaying;
                else if (_replayBtnRects[1].Contains(dp)) ReplaySpeedIdx = (ReplaySpeedIdx + 1) % 3;
                else if (_replayBtnRects[2].Contains(dp)) ReplayCamTrackside = !ReplayCamTrackside;
                else if (_replayBtnRects[3].Contains(dp)) ReplayExitRequested = true;
                Debug.Log("[ApexLean] replay tap playing=" + ReplayPlaying
                    + " speed=" + ReplaySpeeds[ReplaySpeedIdx]
                    + " cam=" + (ReplayCamTrackside ? "TRACKSIDE" : "CHASE"));
                return;
            }
            switch (Race.RaceState)
            {
                case RaceManager.State.Menu:
                    if (MenuScr == MenuScreen.Setup)
                    {
                        if (_backRect.Contains(dp)) { MenuScr = MenuScreen.Main; return; }
                        if (SetupTap(dp)) return;
                        if (_menuSettingRows[0].Contains(dp)) { AudioOn = !AudioOn; SaveSettings(); return; }
                        if (_menuSettingRows[1].Contains(dp)) { CamIdx = (CamIdx + 1) % 3; SaveSettings(); return; }
                        if (_menuSettingRows[2].Contains(dp)) { CyclePerf(); return; }
                        for (int i = 0; i < 3; i++)
                            if (_chipRects[i].Contains(dp))
                            {
                                if (i == 0) { EnvConfig.TimeIdx = (EnvConfig.TimeIdx + 1) % 3; EnvConfig.Save(); EnvChanged = true; }
                                else if (i == 1) { EnvConfig.WeatherIdx = (EnvConfig.WeatherIdx + 1) % 3; EnvConfig.Save(); EnvChanged = true; }
                                else { Difficulty.Idx = (Difficulty.Idx + 1) % 3; Difficulty.Save(); }
                                return;
                            }
                        return;
                    }
                    if (MenuScr == MenuScreen.Garage) { GarageTap(dp); return; }
                    if (MenuScr == MenuScreen.Championship) { ChampTap(dp); return; }
                    if (MenuScr == MenuScreen.Stats)
                    {
                        if (_backRect.Contains(dp)) { MenuScr = MenuScreen.Main; return; }
                        for (int i = 0; i < 3; i++)
                            if (_statsTrackRects[i].Contains(dp)) { StatsTrack = i; return; }
                        return;
                    }
                    for (int i = 0; i < 3; i++)
                        if (_trackRects[i].Contains(dp))
                        {
                            if (SelectedTrack != i)
                            { SelectedTrack = i; StatsTrack = i; TrackChanged = true; SaveSettings(); }
                            Debug.Log("[ApexLean] track select " + ProgressStore.TrackNames[i]);
                            return;
                        }
                    if (_setupBtnRect.Contains(dp)) { MenuScr = MenuScreen.Setup; return; }
                    if (_garageRect.Contains(dp)) { MenuScr = MenuScreen.Garage; return; }
                    if (_statsRect.Contains(dp)) { MenuScr = MenuScreen.Stats; return; }
                    if (_champRect.Contains(dp)) { MenuScr = MenuScreen.Championship; return; }
                    if (_qualiRect.Contains(dp))
                    { PendingStart = StartKind.Quali; StartRequested = true; return; }
                    if (_sprintRect.Contains(dp))
                    { SelectedMode = 4; SaveSettings();
                      Debug.Log("[ApexLean] mode select SPRINT 3 LAP"); return; }
                    for (int i = 0; i < 3; i++)
                        if (_chipRects[i].Contains(dp))
                        {
                            if (i == 0) { EnvConfig.TimeIdx = (EnvConfig.TimeIdx + 1) % 3; EnvConfig.Save(); EnvChanged = true; }
                            else if (i == 1) { EnvConfig.WeatherIdx = (EnvConfig.WeatherIdx + 1) % 3; EnvConfig.Save(); EnvChanged = true; }
                            else { Difficulty.Idx = (Difficulty.Idx + 1) % 3; Difficulty.Save(); }
                            return;
                        }
                    for (int i = 0; i < 4; i++)
                        if (_modeRects[i].Contains(dp))
                        { SelectedMode = i; SaveSettings();
                          Debug.Log("[ApexLean] mode select " + ModeNames[i]); return; }
                    if (SetupTap(dp)) return;
                    if (_menuSettingRows[0].Contains(dp)) { AudioOn = !AudioOn; SaveSettings(); return; }
                    if (_menuSettingRows[1].Contains(dp)) { CamIdx = (CamIdx + 1) % 3; SaveSettings(); return; }
                    if (_menuSettingRows[2].Contains(dp)) { CyclePerf(); return; }
                    if (_startRect.Contains(dp))
                    { PendingStart = StartKind.Normal; StartRequested = true; return; }
                    break;
                case RaceManager.State.Finished:
                    if (_replayRect.Contains(dp) && ReplayStore.Has) ReplayRequested = true;
                    else if (_contextRect.Contains(dp))
                    {
                        if (Race.ChampRound >= 0)
                        { MenuScr = MenuScreen.Championship; MenuRequested = true; }
                        else if (Race.Qualifying)
                        { SelectedMode = 0; PendingStart = StartKind.Normal; StartRequested = true; }
                    }
                    else if (_restartRect.Contains(dp)) RestartRequested = true;
                    else if (_menuRect.Contains(dp)) MenuRequested = true;
                    break;
                case RaceManager.State.Paused:
                    if (_resumeRect.Contains(dp)) Race.SetPaused(false);
                    else if (_pauseRestartRect.Contains(dp)) RestartRequested = true;
                    else if (_quitRect.Contains(dp)) MenuRequested = true;
                    else if (_settingRows[0].Contains(dp)) { AudioOn = !AudioOn; SaveSettings(); }
                    else if (_settingRows[1].Contains(dp))
                    {
                        var s = Race.Player.Setup;
                        s.SteerSensitivity += 0.2f;
                        if (s.SteerSensitivity > 1.81f) s.SteerSensitivity = 0.6f;
                        s.ClampAll(); SaveSetup(s);
                    }
                    else if (_settingRows[2].Contains(dp)) { CamIdx = (CamIdx + 1) % 3; SaveSettings(); }
                    else if (_settingRows[3].Contains(dp)) CyclePerf();
                    break;
                default: // Countdown / Racing
                    if (_pauseRect.Contains(dp)) Race.SetPaused(true);
                    else if (_resetRect.Contains(dp) && Race.RaceState == RaceManager.State.Racing
                             && !Race.Player.Crashed) Race.Respawn(true);
                    break;
            }
        }
        void DrawButton(Rect r, string label, Color tint, bool selected, bool small = false)
        {
            Color old = GUI.color;
            // Menu button: selected = solid accent, unselected = dark
            // glass so bike/track/private-bg show through (no blue wall)
            GUI.color = selected ? new Color(tint.r, tint.g, tint.b, 0.96f)
                                 : new Color(0.04f, 0.08f, 0.16f, 0.66f);
            GUI.DrawTexture(r, _panel);
            GUI.color = new Color(1f, 1f, 1f, selected ? 0.35f : 0.16f);
            GUI.DrawTexture(new Rect(r.x + 8, r.y + 2, r.width - 16, 2), _white);
            if (selected)
            {
                GUI.color = Color.white;
                GUI.DrawTexture(new Rect(r.x, r.y + 5, 5, r.height - 10), _white);
            }
            GUI.color = old;
            GUI.Label(r, label, small ? _btnSmall : _btn);
        }
        string CamLabel() { return CamIdx == 0 ? "DEKAT" : CamIdx == 1 ? "STD" : "JAUH"; }

        void OnGUI()
        {
            EnsureStyles();
            if (QaHideHud) return;
            float W = Screen.width, H = Screen.height;
            // Private personal menu background (full image as-is),
            // main choice menu only so garage bike stays visible.
            // Shifted right a touch so the center character clears
            // the left nav column.
            GUI.matrix = Matrix4x4.identity;
            if (PrivateBg != null && Race != null
                && Race.RaceState == RaceManager.State.Menu
                && MenuScr == MenuScreen.Main && !ReplayActive)
            {
                Color oc0 = GUI.color;
                GUI.color = new Color(0.02f, 0.03f, 0.06f, 1f);
                GUI.DrawTexture(new Rect(0, 0, W, H), _white);
                GUI.color = oc0;
                float shift = W * 0.045f;
                GUI.DrawTexture(new Rect(shift, 0, W, H), PrivateBg,
                    ScaleMode.StretchToFill);
            }
            float pad = Mathf.Min(W, H) * 0.185f; // Stage E touch size
            Controls.GasRect = new Rect(W - pad - 14, H - pad - 14, pad, pad);
            Controls.BrakeRect = new Rect(W - pad * 2 - 28, H - pad - 14, pad, pad);
            Controls.LeftRect = new Rect(14, H - pad - 14, pad, pad);
            Controls.RightRect = new Rect(pad + 28, H - pad - 14, pad, pad);
            Controls.GearDownRect = new Rect(14, H - pad * 1.5f, pad * 0.8f, pad * 0.42f);
            Controls.GearUpRect = new Rect(pad + 28, H - pad * 1.5f, pad * 0.8f, pad * 0.42f);
            float gs = Mathf.Min(W / 1280f, H / 720f);
            _gs = gs; _ox = (W - 1280f * gs) / 2f; _oy = (H - 720f * gs) / 2f;
            GUI.matrix = Matrix4x4.TRS(new Vector3(_ox, _oy, 0f),
                Quaternion.identity, new Vector3(gs, gs, 1f));
            W = 1280f; H = 720f;

            if (ReplayActive) { DrawReplay(W, H); return; }
            if (Race.RaceState == RaceManager.State.Menu)
            {
                if (MenuScr == MenuScreen.Garage) DrawGarage(W, H);
                else if (MenuScr == MenuScreen.Stats) DrawStats(W, H);
                else if (MenuScr == MenuScreen.Championship) DrawChamp(W, H);
                else if (MenuScr == MenuScreen.Setup) DrawSetupScreen(W, H);
                else DrawMenu(W, H);
                return;
            }
            if (Race.RaceState == RaceManager.State.Finished) { DrawResults(W, H); return; }
            DrawRaceHud(W, H, pad);
            if (Race.RaceState == RaceManager.State.Countdown) DrawLights(W);
            if (Race.Paused) DrawPause(W, H);
        }

        void DrawMenu(float W, float H)
        {
            // Stage E menu awal (reverted studio/broadcast): solid
            // buttons left, SETUP MOTOR panel right, centre clear for
            // bike / private FF background character.
            _setupBtnRect = new Rect(-999, -999, 1, 1);
            Panel(new Rect(24, 16, 470, 106), 0.92f);
            GUI.Label(new Rect(24, 22, 470, 58), "APEX LEAN", _title2);
            string[] trackKm = { "4.4km", "4.2km", "4.5km" };
            GUI.Label(new Rect(44, 82, 440, 26),
                ProgressStore.TrackNames[SelectedTrack] + " " + trackKm[SelectedTrack]
                + " - 10 RIVAL - GRID 11", _small);
            GUI.Label(new Rect(44, 100, 440, 22), "made by king yarrr - v1.0", _small);
            string[] trackLabels = { "JEREZ", "PANTAI SENJA", "KABUT PUNCAK" };
            for (int i = 0; i < 3; i++)
            {
                Rect r = new Rect(24 + i * 160, 130, 152, 46);
                _trackRects[i] = r;
                DrawButton(r, trackLabels[i],
                    SelectedTrack == i ? new Color(0.05f, 0.62f, 0.68f)
                                       : new Color(0.10f, 0.32f, 0.80f),
                    SelectedTrack == i, true);
            }
            float y = 186f;
            for (int i = 0; i < 5; i++)
            {
                Rect r = new Rect(24, y, 470, 44); y += 50f;
                if (i < 4) _modeRects[i] = r; else _sprintRect = r;
                DrawButton(r, ModeNames[i],
                    SelectedMode == i ? new Color(0.88f, 0.08f, 0.10f)
                                      : new Color(0.10f, 0.28f, 0.68f),
                    SelectedMode == i);
            }
            _champRect = new Rect(24, y, 231, 44);
            string champLabel = !ChampStore.Active ? "CHAMPIONSHIP"
                : ChampStore.Finished ? "CHAMP JUARA!"
                : "CHAMP R" + (ChampStore.NextRound + 1) + "/6";
            DrawButton(_champRect, champLabel, new Color(0.72f, 0.50f, 0.06f),
                ChampStore.Active, true);
            _qualiRect = new Rect(263, y, 231, 44);
            DrawButton(_qualiRect, "QUALIFYING", new Color(0.42f, 0.18f, 0.72f),
                false, true);
            y += 52f;
            _startRect = new Rect(24, y, 470, 58);
            DrawButton(_startRect, "TAP TO RACE", new Color(0.92f, 0.08f, 0.10f), true);
            y += 66f;
            _garageRect = new Rect(24, y, 231, 46);
            _statsRect = new Rect(263, y, 231, 46);
            DrawButton(_garageRect, "GARAGE", new Color(0.10f, 0.32f, 0.72f), false, true);
            DrawButton(_statsRect, "STATS + RANK", new Color(0.10f, 0.32f, 0.72f), false, true);
            y += 54f;
            string[] chips = {
                "WAKTU " + EnvConfig.TimeNames[EnvConfig.TimeIdx],
                "CUACA " + (EnvConfig.WeatherIdx == 2 ? "HUJAN" : EnvConfig.WeatherNames[EnvConfig.WeatherIdx]),
                "LEVEL " + Difficulty.Names[Difficulty.Idx] };
            for (int i = 0; i < 3; i++)
            {
                Rect r = new Rect(24 + i * 160, y, 152, 42);
                _chipRects[i] = r;
                DrawButton(r, chips[i],
                    i == 2 ? new Color(0.72f, 0.50f, 0.06f)
                           : new Color(0.05f, 0.58f, 0.62f), true, true);
            }
            GUI.Label(new Rect(24, y + 46, 470, 24),
                "GAS/REM kanan, steer kiri. Grip cuaca "
                + Mathf.RoundToInt(EnvConfig.Grip * 100f) + "% - setup di kanan.", _small);
            // right: setup panel permanent like awal + settings rows
            DrawSetup(new Rect(896, 16, 360, 452));
            string[] rows = { "Audio", "Kamera", "Grafik" };
            string[] vals = { AudioOn ? "ON" : "OFF", CamLabel(), PerfConfig.Names[PerfConfig.ModeIdx] };
            for (int i = 0; i < 3; i++)
            {
                Rect r = new Rect(896, 478 + i * 50, 360, 42);
                _menuSettingRows[i] = r;
                Color old = GUI.color;
                GUI.color = new Color(0.03f, 0.06f, 0.13f, 0.70f);
                GUI.DrawTexture(r, _panel);
                GUI.color = new Color(0.88f, 0.08f, 0.10f, 0.95f);
                GUI.DrawTexture(new Rect(r.x, r.y + 5, 5, r.height - 10), _white);
                GUI.color = old;
                GUI.Label(new Rect(r.x + 18, r.y + 7, 330, 30),
                    rows[i] + "            " + vals[i], _mid);
            }
            Panel(new Rect(896, 626, 360, 70), 0.88f);
            GUI.Label(new Rect(912, 630, 332, 62),
                "SuperGP v1 by SuperBiker (CC BY) - salvav2 (CC BY) - antoniopepe (CC BY). Fan-made, bukan MotoGP resmi.", _small);
        }
        void DrawSetupScreen(float W, float H)
        {
            // kept for QA/state compatibility; main menu shows setup
            // panel directly like awal, no separate setup screen nav.
            Panel(new Rect(36, 24, 560, 120), 0.92f);
            GUI.Label(new Rect(36, 36, 560, 64), "SETUP", _title2);
            GUI.Label(new Rect(64, 102, 520, 28),
                "Tap baris = ubah - tersimpan otomatis - made by king yarrr", _small);
            DrawSetup(new Rect(36, 160, 560, 452));
            string[] chips = {
                "WAKTU  " + EnvConfig.TimeNames[EnvConfig.TimeIdx],
                "CUACA  " + (EnvConfig.WeatherIdx == 2 ? "HUJAN" : EnvConfig.WeatherNames[EnvConfig.WeatherIdx]),
                "LEVEL  " + Difficulty.Names[Difficulty.Idx] };
            for (int i = 0; i < 3; i++)
            {
                Rect r = new Rect(644, 160 + i * 64, 584, 54);
                _chipRects[i] = r;
                DrawButton(r, chips[i],
                    i == 2 ? new Color(0.72f, 0.50f, 0.06f)
                           : new Color(0.05f, 0.58f, 0.62f), true);
            }
            string[] rows = { "Audio", "Kamera", "Grafik" };
            string[] vals = { AudioOn ? "ON" : "OFF", CamLabel(), PerfConfig.Names[PerfConfig.ModeIdx] };
            for (int i = 0; i < 3; i++)
            {
                Rect r = new Rect(644, 372 + i * 62, 584, 52);
                _menuSettingRows[i] = r;
                DrawButton(r, rows[i] + "   " + vals[i],
                    new Color(0.10f, 0.32f, 0.72f), false);
            }
            _backRect = new Rect(988, 632, 240, 56);
            DrawButton(_backRect, "BACK", new Color(0.92f, 0.08f, 0.10f), true);
        }

        void ChampTap(Vector2 dp)
        {
            if (_champPrimaryRect.Contains(dp))
            {
                if (!ChampStore.Active || ChampStore.Finished) ChampStore.StartSeason();
                PendingStart = StartKind.Champ; StartRequested = true;
                return;
            }
            if (_champResetRect.Contains(dp)) { ChampStore.Reset(); return; }
            if (_backRect.Contains(dp)) MenuScr = MenuScreen.Main;
        }
        void DrawChamp(float W, float H)
        {
            Color oc = GUI.color;
            GUI.color = new Color(0.01f, 0.02f, 0.05f, 0.28f);
            GUI.DrawTexture(new Rect(0, 0, W, H), _white);
            GUI.color = oc;
            Panel(new Rect(36, 24, 580, 648), 0.92f);
            GUI.Label(new Rect(48, 36, 556, 56), "CHAMPIONSHIP", _title2);
            GUI.Label(new Rect(64, 96, 540, 30),
                ChampStore.Finished ? "Musim selesai - made by king yarrr"
                : ChampStore.Active ? "Musim jalan: round " + (ChampStore.NextRound + 1) + " dari 6 (tersimpan)"
                : "6 round, 3 track, poin 25-20-16-13-11-10-9-8-7-6-5", _small);
            float y = 136f;
            for (int i = 0; i < ChampStore.Calendar.Length; i++)
            {
                var r = ChampStore.Calendar[i];
                bool done = ChampStore.Active && i < ChampStore.NextRound;
                bool next = ChampStore.Active && !ChampStore.Finished && i == ChampStore.NextRound;
                if (next)
                {
                    Color o2 = GUI.color;
                    GUI.color = new Color(0.85f, 0.08f, 0.10f, 0.45f);
                    GUI.DrawTexture(new Rect(52, y - 2, 548, 52), _round);
                    GUI.color = o2;
                }
                GUI.Label(new Rect(64, y, 540, 30),
                    (done ? "[x] " : next ? "[>] " : "[ ] ")
                    + "R" + (i + 1) + " " + r.Name + " - " + ProgressStore.TrackNames[r.Track]
                    + " " + r.Laps + " lap", next ? _mid : _small);
                GUI.Label(new Rect(88, y + 26, 520, 24),
                    EnvConfig.TimeNames[r.Time] + " - " + EnvConfig.WeatherNames[r.Weather]
                    + " - grip " + Mathf.RoundToInt(EnvConfig.GripScale[r.Weather] * 100f) + "%", _small);
                y += 56f;
            }
            var log = ChampStore.RoundLog();
            if (log.Count > 0)
                GUI.Label(new Rect(64, y + 4, 540, 28),
                    "Terakhir: " + log[log.Count - 1], _small);
            Panel(new Rect(644, 24, 600, 648), 0.92f);
            GUI.Label(new Rect(656, 36, 576, 56),
                ChampStore.Finished ? "JUARA MUSIM" : "STANDINGS", _title2);
            var rows = ChampStore.Standings();
            for (int i = 0; i < rows.Count; i++)
            {
                float ry = 104 + i * 34;
                if (rows[i].IsPlayer || (ChampStore.Finished && i == 0))
                {
                    Color o2 = GUI.color;
                    GUI.color = ChampStore.Finished && i == 0
                        ? new Color(0.85f, 0.65f, 0.05f, 0.60f)
                        : new Color(0.85f, 0.08f, 0.10f, 0.55f);
                    GUI.DrawTexture(new Rect(660, ry - 2, 568, 34), _round);
                    GUI.color = o2;
                }
                GUI.Label(new Rect(676, ry, 540, 30),
                    (i + 1) + ".  " + rows[i].Code + "  " + rows[i].Name
                    + "   " + rows[i].Points + " pts"
                    + (rows[i].Wins > 0 ? "  (" + rows[i].Wins + " win)" : ""),
                    rows[i].IsPlayer ? _mid : _small);
            }
            if (ChampStore.Finished)
                GUI.Label(new Rect(676, 104 + 11 * 34 + 6, 540, 34),
                    "JUARA: " + rows[0].Name + " - " + rows[0].Points + " pts", _mid);
            _champPrimaryRect = new Rect(668, 540, 270, 56);
            _champResetRect = new Rect(950, 540, 270, 56);
            string primary = !ChampStore.Active ? "MULAI MUSIM"
                : ChampStore.Finished ? "MUSIM BARU"
                : "RACE ROUND " + (ChampStore.NextRound + 1);
            DrawButton(_champPrimaryRect, primary, new Color(0.85f, 0.08f, 0.10f), true);
            DrawButton(_champResetRect, "RESET SEASON", new Color(0.05f, 0.10f, 0.20f), false);
            _backRect = new Rect(668, 604, 270, 48);
            DrawButton(_backRect, "BACK", new Color(0.05f, 0.10f, 0.20f), false);
        }

        void DrawReplay(float W, float H)
        {
            Panel(new Rect(36, 24, 470, 86), 0.85f);
            GUI.Label(new Rect(56, 32, 440, 48), "REPLAY", _title2);
            GUI.Label(new Rect(86, 78, 420, 28),
                Fmt(ReplayTime) + " / " + Fmt(ReplayDuration)
                + "   " + ReplaySpeeds[ReplaySpeedIdx].ToString("0.0") + "x   "
                + (ReplayCamTrackside ? "TRACKSIDE CAM" : "CHASE CAM")
                + "   " + EnvConfig.Label, _small);
            string[] labels = {
                ReplayPlaying ? "II PAUSE" : "> PLAY",
                "SPEED " + ReplaySpeeds[ReplaySpeedIdx].ToString("0.0") + "x",
                ReplayCamTrackside ? "CAM: TRACKSIDE" : "CAM: CHASE",
                "EXIT REPLAY" };
            for (int i = 0; i < 4; i++)
            {
                Rect r = new Rect(W / 2 - 470 + i * 240, H - 92, 224, 64);
                _replayBtnRects[i] = r;
                DrawButton(r, labels[i],
                    i == 3 ? new Color(0.85f, 0.08f, 0.10f) : new Color(0.05f, 0.10f, 0.20f),
                    i == 0 && ReplayPlaying);
            }
            // progress bar
            Panel(new Rect(W / 2 - 470, H - 118, 940, 16), 0.70f);
            Bar(new Rect(W / 2 - 462, H - 113, 924, 6),
                ReplayDuration > 0f ? ReplayTime / ReplayDuration : 0f,
                new Color(0.85f, 0.08f, 0.10f));
        }

        void SwatchRow(Rect[] rects, Color[] cols, int selected, float x, float y, float size)
        {
            for (int i = 0; i < cols.Length; i++)
            {
                Rect r = new Rect(x + i * (size + 8), y, size, size);
                rects[i] = r;
                Color old = GUI.color;
                if (i == selected)
                {
                    GUI.color = Color.white;
                    GUI.DrawTexture(new Rect(r.x - 3, r.y - 3, r.width + 6, r.height + 6), _round);
                }
                GUI.color = cols[i];
                GUI.DrawTexture(r, _round);
                GUI.color = old;
            }
        }
        void DrawGarage(float W, float H)
        {
            Panel(new Rect(36, 28, 500, 110), 0.66f);
            GUI.Label(new Rect(56, 40, 470, 64), "GARAGE", _title2);
            GUI.Label(new Rect(86, 100, 440, 30),
                "King Yarrr #" + GarageConfig.Number + " - made by king yarrr", _small);
            Panel(new Rect(36, H - 92, 640, 44), 0.60f);
            GUI.Label(new Rect(56, H - 84, 610, 32),
                "Drag kiri/kanan = putar motor, pinch = zoom. Tap warna = ganti.", _small);
            Panel(new Rect(760, 28, 484, 604), 0.88f);
            float x = 788f;
            GUI.Label(new Rect(x, 44, 430, 32),
                "LIVERY MOTOR - " + GarageConfig.LiveryNames[GarageConfig.Livery], _mid);
            SwatchRow(_liveryRects, GarageConfig.LiveryColors, GarageConfig.Livery, x, 82, 48);
            GUI.Label(new Rect(x, 146, 430, 32),
                "WARNA SUIT - " + GarageConfig.SuitNames[GarageConfig.Suit], _mid);
            SwatchRow(_suitRects, GarageConfig.SuitColors, GarageConfig.Suit, x, 184, 48);
            GUI.Label(new Rect(x, 248, 430, 32),
                "HELMET - " + GarageConfig.HelmetNames[GarageConfig.Helmet], _mid);
            SwatchRow(_helmetRects, GarageConfig.HelmetColors, GarageConfig.Helmet, x, 286, 48);
            GUI.Label(new Rect(x, 350, 430, 32), "NOMOR MOTOR", _mid);
            for (int i = 0; i < GarageConfig.Numbers.Length; i++)
            {
                Rect r = new Rect(x + i * 74, 388, 66, 54);
                _numberRects[i] = r;
                DrawButton(r, GarageConfig.Numbers[i].ToString(),
                    GarageConfig.NumberIdx == i ? new Color(0.85f, 0.08f, 0.10f)
                                                : new Color(0.05f, 0.10f, 0.20f),
                    GarageConfig.NumberIdx == i);
            }
            GUI.Label(new Rect(x, 458, 440, 56),
                "Pilihan tersimpan otomatis (PlayerPrefs),\nlangsung dipakai di race.", _small);
            _backRect = new Rect(x, 540, 428, 64);
            DrawButton(_backRect, "BACK TO MENU", new Color(0.85f, 0.08f, 0.10f), true);
        }
        void GarageTap(Vector2 dp)
        {
            for (int i = 0; i < _liveryRects.Length; i++)
                if (_liveryRects[i].Contains(dp)) { GarageConfig.Livery = i; GarageConfig.Save(); return; }
            for (int i = 0; i < _suitRects.Length; i++)
                if (_suitRects[i].Contains(dp)) { GarageConfig.Suit = i; GarageConfig.Save(); return; }
            for (int i = 0; i < _helmetRects.Length; i++)
                if (_helmetRects[i].Contains(dp)) { GarageConfig.Helmet = i; GarageConfig.Save(); return; }
            for (int i = 0; i < _numberRects.Length; i++)
                if (_numberRects[i].Contains(dp)) { GarageConfig.NumberIdx = i; GarageConfig.Save(); return; }
            if (_backRect.Contains(dp)) MenuScr = MenuScreen.Main;
        }
        void DrawStats(float W, float H)
        {
            Color oc = GUI.color;
            GUI.color = new Color(0.01f, 0.02f, 0.05f, 0.28f);
            GUI.DrawTexture(new Rect(0, 0, W, H), _white);
            GUI.color = oc;
            Panel(new Rect(36, 24, 580, 648), 0.92f);
            GUI.Label(new Rect(48, 36, 556, 56), "PROFILE + STATS", _title2);
            GUI.Label(new Rect(64, 104, 540, 32),
                "King Yarrr #" + GarageConfig.Number + " - made by king yarrr", _mid);
            GUI.Label(new Rect(64, 142, 540, 32),
                "Race " + ProgressStore.Races + "   Win " + ProgressStore.Wins
                + "   Podium " + ProgressStore.Podiums
                + "   Poin " + ProgressStore.ChampPoints, _mid);
            GUI.Label(new Rect(64, 190, 540, 32), "BEST LAP (per track / mode)", _mid);
            float y = 222f;
            for (int t = 0; t < 3; t++)
            {
                GUI.Label(new Rect(64, y, 540, 26), ProgressStore.TrackNames[t], _mid); y += 27f;
                for (int m = 0; m < 5; m++)
                {
                    float b = ProgressStore.BestLap(t, m);
                    GUI.Label(new Rect(84, y, 520, 23),
                        ProgressStore.ModeNames[m] + "   " + (b > 0f ? Fmt(b) : "- belum ada -"), _small);
                    y += 23f;
                }
                y += 6f;
            }
            Panel(new Rect(644, 24, 600, 648), 0.92f);
            GUI.Label(new Rect(656, 36, 576, 56), "LEADERBOARD LOKAL", _title2);
            for (int i = 0; i < 3; i++)
            {
                Rect r = new Rect(668 + i * 192, 104, 184, 48);
                _statsTrackRects[i] = r;
                DrawButton(r, ProgressStore.TrackNames[i], StatsTrack == i
                    ? new Color(0.05f, 0.55f, 0.65f) : new Color(0.05f, 0.10f, 0.20f),
                    StatsTrack == i, true);
            }
            var board = ProgressStore.Leaderboard(StatsTrack);
            for (int i = 0; i < board.Count && i < 9; i++)
            {
                float ry = 164 + i * 32;
                if (board[i].IsPlayer)
                {
                    Color o2 = GUI.color;
                    GUI.color = new Color(0.85f, 0.08f, 0.10f, 0.55f);
                    GUI.DrawTexture(new Rect(660, ry - 2, 568, 32), _round);
                    GUI.color = o2;
                }
                GUI.Label(new Rect(676, ry, 540, 30),
                    (i + 1) + ".  " + board[i].Name + "   " + Fmt(board[i].Time),
                    board[i].IsPlayer ? _mid : _small);
            }
            GUI.Label(new Rect(668, 462, 560, 32), "RACE TERAKHIR", _mid);
            var hist = ProgressStore.History();
            if (hist.Count == 0)
                GUI.Label(new Rect(676, 498, 540, 28), "- belum ada race selesai -", _small);
            for (int i = 0; i < hist.Count && i < 4; i++)
            {
                string[] f = hist[i].Split('|');
                string line = f.Length >= 4
                    ? f[0] + " " + f[1] + "  " + f[2] + "  best " + f[3] : hist[i];
                GUI.Label(new Rect(676, 498 + i * 28, 540, 28), line, _small);
            }
            _backRect = new Rect(668, 604, 270, 56);
            DrawButton(_backRect, "BACK", new Color(0.85f, 0.08f, 0.10f), true);
        }

        void DrawLights(float W)
        {
            Panel(new Rect(W / 2 - 210, 112, 420, 84), 0.85f);
            int lit = Race.LightsLit;
            for (int i = 0; i < 5; i++)
            {
                Color old = GUI.color;
                GUI.color = i < lit ? new Color(0.95f, 0.10f, 0.12f)
                                    : new Color(1f, 1f, 1f, 0.18f);
                GUI.DrawTexture(new Rect(W / 2 - 176 + i * 74, 128, 52, 52), _dot);
                GUI.color = old;
            }
        }

        void DrawResults(float W, float H)
        {
            Color oc = GUI.color;
            GUI.color = new Color(0.01f, 0.02f, 0.05f, 0.28f);
            GUI.DrawTexture(new Rect(0, 0, W, H), _white);
            GUI.color = oc;
            Panel(new Rect(310, 20, 660, 664), 0.92f);
            var rows = Race.BuildResults();
            int myPos = 1;
            for (int i = 0; i < rows.Count; i++) if (rows[i].IsPlayer) myPos = i + 1;
            GUI.Label(new Rect(340, 28, 600, 64),
                Race.Qualifying ? "QUALIFYING  GRID P" + Race.LastQualiSlot
                : Race.ChampRound >= 0 ? "ROUND " + (Race.ChampRound + 1) + "  P" + myPos
                : Race.RaceMode == RaceManager.Mode.TimeTrial ? "TIME TRIAL"
                : Race.RaceMode == RaceManager.Mode.Sprint ? "SPRINT  P" + myPos
                : "HASIL RACE  P" + myPos, _title);
            float leaderT = rows.Count > 0 && rows[0].Finished ? rows[0].FinishTime : -1f;
            float leaderP = rows.Count > 0 ? rows[0].Progress : 0f;
            for (int i = 0; i < rows.Count && i < 11; i++)
            {
                var r = rows[i];
                float y = 100 + i * 33;
                if (r.IsPlayer)
                {
                    Color o2 = GUI.color;
                    GUI.color = new Color(0.85f, 0.08f, 0.10f, 0.55f);
                    GUI.DrawTexture(new Rect(330, y - 2, 620, 34), _round);
                    GUI.color = o2;
                }
                string gap = i == 0 ? (r.Finished ? Fmt(r.FinishTime) : "LEADER")
                    : r.Finished && leaderT > 0f ? "+" + (r.FinishTime - leaderT).ToString("0.0") + "s"
                    : "+" + Mathf.Max(leaderP - r.Progress, 0f).ToString("0") + "m";
                GUI.Label(new Rect(348, y, 590, 32),
                    (i + 1) + ".  " + r.Code + "  " + r.Name
                    + "   best " + (r.BestLap > 0f ? Fmt(r.BestLap) : "-")
                    + "   " + gap, r.IsPlayer ? _mid : _small);
            }
            float infoY = 100 + Mathf.Min(rows.Count, 11) * 33 + 4;
            GUI.Label(new Rect(348, infoY, 600, 28),
                "Best lap " + (Race.BestLap > 0f ? Fmt(Race.BestLap) : "-")
                + "   Crash " + Race.CrashCount
                + "   Penalty +" + Race.PenaltyTotal.ToString("0") + "s"
                + "   made by king yarrr", _small);
            if (Race.ChampRound >= 0)
                GUI.Label(new Rect(348, infoY + 30, 600, 28),
                    "Poin round ini +" + ChampStore.PointsFor(myPos)
                    + " - total musim " + ChampStore.Points("YOU") + " pts"
                    + (ChampStore.Finished ? " - MUSIM SELESAI" : " - lanjut R" + (ChampStore.NextRound + 1)), _mid);
            else if (Race.RaceMode == RaceManager.Mode.Sprint)
                GUI.Label(new Rect(348, infoY + 30, 600, 28),
                    "Poin sprint +" + SprintConfig.PointsFor(myPos)
                    + " (12-9-7-6-5-4-3-2-1) - total poin " + ProgressStore.ChampPoints, _mid);
            else if (Race.Qualifying)
                GUI.Label(new Rect(348, infoY + 30, 600, 28),
                    "Best " + Fmt(Race.BestLap) + " - pole target "
                    + Fmt(QualiStore.BenchTime(Race.TrackId, 0))
                    + " - start race berikutnya dari P" + Race.LastQualiSlot, _mid);
            _contextRect = new Rect(348, 532, 584, 54);
            if (Race.ChampRound >= 0)
                DrawButton(_contextRect,
                    ChampStore.Finished ? "LIHAT JUARA + STANDINGS" : "STANDINGS + ROUND BERIKUTNYA",
                    new Color(0.55f, 0.38f, 0.05f), true);
            else if (Race.Qualifying)
                DrawButton(_contextRect, "RACE DARI GRID P" + Race.LastQualiSlot,
                    new Color(0.30f, 0.10f, 0.55f), true);
            else _contextRect = new Rect(-999, -999, 1, 1);
            _restartRect = new Rect(348, 596, 186, 58);
            _replayRect = new Rect(546, 596, 186, 58);
            _menuRect = new Rect(744, 596, 188, 58);
            DrawButton(_restartRect, "RACE LAGI", new Color(0.85f, 0.08f, 0.10f), true);
            DrawButton(_replayRect, ReplayStore.Has ? "REPLAY" : "NO REPLAY",
                new Color(0.05f, 0.35f, 0.45f), ReplayStore.Has);
            DrawButton(_menuRect, "MENU", new Color(0.05f, 0.10f, 0.20f), false);
        }

        void DrawPause(float W, float H)
        {
            Color oc = GUI.color;
            GUI.color = new Color(0.01f, 0.02f, 0.05f, 0.62f);
            GUI.DrawTexture(new Rect(0, 0, W, H), _white);
            GUI.color = oc;
            Panel(new Rect(390, 36, 500, 648), 0.94f);
            GUI.Label(new Rect(420, 48, 440, 64), "PAUSED", _title);
            _resumeRect = new Rect(440, 122, 400, 60);
            _pauseRestartRect = new Rect(440, 192, 400, 60);
            _quitRect = new Rect(440, 262, 400, 60);
            DrawButton(_resumeRect, "RESUME", new Color(0.85f, 0.08f, 0.10f), true);
            DrawButton(_pauseRestartRect, "RESTART", new Color(0.05f, 0.10f, 0.20f), false);
            DrawButton(_quitRect, "QUIT TO MENU", new Color(0.05f, 0.10f, 0.20f), false);
            string[] rows = {
                "Audio             " + (AudioOn ? "ON" : "OFF"),
                "Steer sens        " + Race.Player.Setup.SteerSensitivity.ToString("0.0"),
                "Kamera            " + CamLabel(),
                "Grafik            " + PerfConfig.Names[PerfConfig.ModeIdx] };
            for (int i = 0; i < 4; i++)
            {
                Rect row = new Rect(440, 336 + i * 58, 400, 50);
                _settingRows[i] = row;
                Color old = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, 0.10f);
                GUI.DrawTexture(row, _round);
                GUI.color = old;
                GUI.Label(new Rect(row.x + 16, row.y + 9, row.width - 30, 32), rows[i], _mid);
            }
            GUI.Label(new Rect(440, 576, 400, 28),
                "Grafik AUTO = resolusi+shadow menyesuaikan FPS.\nTekstur tetap HD. made by king yarrr", _small);
        }

        void DrawRaceHud(float W, float H, float pad)
        {
            var p = Race.Player;
            // top-left: position / lap / times / sector / gap
            Panel(new Rect(12, 10, 332, 130), 0.72f);
            GUI.Label(new Rect(24, 14, 300, 34),
                "P" + Race.PlayerPosition() + "/" + Race.GridSize
                + "   LAP " + Mathf.Min(Race.Lap, Race.TotalLaps) + "/"
                + (Race.RaceMode == RaceManager.Mode.Practice ? "-" : Race.TotalLaps.ToString()), _mid);
            GUI.Label(new Rect(24, 46, 300, 26),
                Fmt(Race.LapTime) + "  Last " + (Race.LastLap > 0f ? Fmt(Race.LastLap) : "-"), _small);
            GUI.Label(new Rect(24, 70, 300, 26),
                "Best " + (Race.BestLap > 0f ? Fmt(Race.BestLap) : "-")
                + "   S" + Race.Sector + " " + Race.SectorTime.ToString("0.0"), _small);
            GUI.Label(new Rect(24, 94, 300, 24), GapText(), _small);
            GUI.Label(new Rect(24, 112, 310, 22),
                (Race.Qualifying ? "QUALIFYING - " : Race.ChampRound >= 0
                    ? "CHAMP R" + (Race.ChampRound + 1) + "/6 - " : "")
                + EnvConfig.Label + " - grip " + Mathf.RoundToInt(EnvConfig.Grip * 100f)
                + "% - " + Difficulty.Names[Difficulty.Idx]
                + (Race.RaceMode == RaceManager.Mode.TimeTrial && ReplayStore.HasGhost(Race.TrackId)
                    ? " - GHOST " + Fmt(ReplayStore.GhostLap(Race.TrackId)) : ""), _small);

            // timing tower: all 11, live order, player highlighted
            if (Race.ActiveRivals > 0)
            {
                Panel(new Rect(12, 148, 198, 248), 0.66f);
                // Stage E GC: reused buffers + insertion sort, no
                // List/Tuple/lambda allocation per frame in race HUD.
                int nE = Race.ActiveRivals + 1;
                _towerProg[0] = Race.PlayerProgress; _towerStart[0] = Race.PlayerStartDist;
                _towerIdx[0] = -1;
                for (int i = 0; i < Race.ActiveRivals; i++)
                {
                    _towerProg[i + 1] = Race.Rivals[i].Progress;
                    _towerStart[i + 1] = Race.Rivals[i].StartDist;
                    _towerIdx[i + 1] = i;
                }
                for (int i = 1; i < nE; i++)
                {
                    float pr = _towerProg[i], st = _towerStart[i]; int id = _towerIdx[i], j = i - 1;
                    while (j >= 0 && (_towerProg[j] < pr
                           || (_towerProg[j] == pr && _towerStart[j] < st)))
                    {
                        _towerProg[j + 1] = _towerProg[j]; _towerStart[j + 1] = _towerStart[j];
                        _towerIdx[j + 1] = _towerIdx[j]; j--;
                    }
                    _towerProg[j + 1] = pr; _towerStart[j + 1] = st; _towerIdx[j + 1] = id;
                }
                for (int i = 0; i < nE; i++)
                {
                    bool isYou = _towerIdx[i] < 0;
                    float gap = Race.RaceState == RaceManager.State.Countdown
                        ? _towerProg[i] + _towerStart[i] - Race.PlayerDist
                        : _towerProg[i] - Race.PlayerProgress;
                    Color old = GUI.color;
                    if (isYou) GUI.color = new Color(1f, 0.85f, 0.20f);
                    GUI.Label(new Rect(24, 154 + i * 22, 172, 22),
                        (i + 1) + " " + (isYou ? "YOU " + GarageConfig.Number
                                               : Race.Rivals[_towerIdx[i]].Code) + "  "
                        + (isYou ? "" : (gap >= 0 ? "+" : "") + gap.ToString("0") + "m"), _small);
                    GUI.color = old;
                }
            }
            _resetRect = new Rect(14, 404, 122, 44);
            DrawButton(_resetRect, "RESET", new Color(0.05f, 0.10f, 0.20f), false, true);

            DrawMinimap(new Rect(W / 2 - 104, 10, 208, 86));
            if (Race.Qualifying)
            {
                Panel(new Rect(W / 2 - 290, 160, 580, 40), 0.80f);
                GUI.Label(new Rect(W / 2 - 278, 166, 560, 32),
                    "QUALI best " + (Race.BestLap > 0f ? Fmt(Race.BestLap) : "-")
                    + "  pole " + Fmt(QualiStore.BenchTime(Race.TrackId, 0))
                    + "  grid P" + QualiStore.GridSlotFor(Race.BestLap, Race.TrackId), _mid);
            }

            // top-right: assists + tires
            Panel(new Rect(W - 322, 10, 310, 104), 0.72f);
            GUI.Label(new Rect(W - 288, 14, 270, 28),
                "TCS" + p.Setup.Tcs + "  AW" + p.Setup.Aw + "  EBS" + p.Setup.Ebs + "  PWR" + p.Setup.Pwr, _mid);
            GUI.Label(new Rect(W - 288, 44, 130, 22),
                "F " + p.TireTempF.ToString("0") + "C", _small);
            Bar(new Rect(W - 288, 68, 130, 9), 1f - p.TireWearF, TireColor(p.TireTempF));
            GUI.Label(new Rect(W - 148, 44, 130, 22),
                "R " + p.TireTempR.ToString("0") + "C", _small);
            Bar(new Rect(W - 148, 68, 130, 9), 1f - p.TireWearR, TireColor(p.TireTempR));
            GUI.Label(new Rect(W - 288, 82, 58, 20), "GRIP F", _small);
            Bar(new Rect(W - 230, 86, 72, 7), p.GripUseF, GripColor(p.GripUseF));
            GUI.Label(new Rect(W - 148, 82, 58, 20), "GRIP R", _small);
            Bar(new Rect(W - 90, 86, 72, 7), p.GripUseR, GripColor(p.GripUseR));
            _pauseRect = new Rect(W - 136, 122, 122, 44);
            DrawButton(_pauseRect, "II PAUSE", new Color(0.05f, 0.10f, 0.20f), false, true); // small: no wrap/clip

            float btnTopDesign = (Screen.height - pad - 14f - _oy) / _gs;
            DrawSpeedo(new Rect(W - 288, btnTopDesign - 190f, 274, 178));

            // sector flash under minimap
            if (Race.SectorFlash > 0f && Race.SectorFlashIdx >= 0
                && Race.RaceState == RaceManager.State.Racing)
            {
                int si = Race.SectorFlashIdx;
                Panel(new Rect(W / 2 - 150, 102, 300, 38), 0.58f);
                bool isBest = Race.BestSector[si] > 0f
                    && Mathf.Abs(Race.LastSector[si] - Race.BestSector[si]) < 0.001f;
                Color oc4 = GUI.color;
                GUI.color = isBest ? new Color(0.35f, 1f, 0.45f) : Color.white;
                GUI.Label(new Rect(W / 2 - 138, 107, 280, 30),
                    "S" + (si + 1) + "  " + Race.LastSector[si].ToString("0.000")
                    + (isBest ? "  BEST" : ""), _mid);
                GUI.color = oc4;
            }
            if (p.TuckWarn || p.Sliding || p.Wheelie > 0.55f)
            {
                Panel(new Rect(W / 2 - 150, 160, 300, 40), 0.66f);
                string warn = p.TuckWarn ? "FRONT GRIP!" : p.Sliding ? "REAR SLIDE" : "WHEELIE";
                Color oc3 = GUI.color; GUI.color = new Color(1f, 0.75f, 0.15f);
                GUI.Label(new Rect(W / 2 - 140, 166, 280, 32), warn, _mid);
                GUI.color = oc3;
            }
            DrawSpeedLines(W, H, p.SpeedKmh);
            // center messages / banners
            if (Race.GoTimer > 0f)
            {
                Color og = GUI.color; GUI.color = new Color(0.30f, 1f, 0.40f);
                GUI.Label(new Rect(W / 2 - 110, H * 0.30f, 220, 80), "GO!", _title);
                GUI.color = og;
            }
            else if (Race.MessageTimer > 0f && Race.Message != "" && !p.Crashed)
                GUI.Label(new Rect(W / 2 - 260, H * 0.26f, 520, 64), Race.Message, _big);
            if (p.Crashed)
            {
                GUI.Label(new Rect(W / 2 - 260, H * 0.28f, 520, 64), "CRASH!", _big);
                GUI.Label(new Rect(W / 2 - 260, H * 0.28f + 64, 520, 36),
                    "respawn " + Mathf.Max(Race.CrashTimer, 0f).ToString("0.0") + "s  (+3s penalty)", _mid);
            }
            else if (Race.WrongWay)
            {
                Panel(new Rect(W / 2 - 270, 208, 540, 52), 0.85f);
                Color ow = GUI.color; GUI.color = new Color(1f, 0.30f, 0.25f);
                GUI.Label(new Rect(W / 2 - 260, 216, 520, 40),
                    "WRONG WAY! tap RESET", _mid);
                GUI.color = ow;
            }
            else if (Race.OffTrackTimer > 1.2f)
            {
                Panel(new Rect(W / 2 - 270, 208, 540, 52), 0.80f);
                GUI.Label(new Rect(W / 2 - 260, 216, 520, 40),
                    "OFF TRACK - tap RESET buat balik", _mid);
            }
            TouchButton(Controls.GasRect, "GAS", new Color(0.12f, 0.48f, 0.22f), Controls.Throttle);
            TouchButton(Controls.BrakeRect, "REM", new Color(0.68f, 0.14f, 0.14f), Controls.Brake);
            TouchButton(Controls.LeftRect, "<", new Color(0.05f, 0.10f, 0.20f), Controls.Steer < -0.05f);
            TouchButton(Controls.RightRect, ">", new Color(0.05f, 0.10f, 0.20f), Controls.Steer > 0.05f);
            TouchButton(Controls.GearDownRect, "G-", new Color(0.05f, 0.10f, 0.20f), false);
            TouchButton(Controls.GearUpRect, "G+", new Color(0.05f, 0.10f, 0.20f), false);
        }

        readonly Rect[] _setupRows = new Rect[8];
        void DrawSetup(Rect r)
        {
            var s = Race.Player.Setup;
            Panel(r, 0.66f);
            GUI.Label(new Rect(r.x + 18, r.y + 8, 460, 30), "SETUP MOTOR (tap = ubah)", _mid);
            string[] labels = {
                "TCS traksi        " + s.Tcs + "/3",
                "AW anti-wheelie   " + s.Aw + "/3",
                "EBS engine brake  " + s.Ebs + "/3",
                "PWR tenaga        " + s.Pwr + "/3",
                "Rem depan         " + Mathf.RoundToInt(s.BrakeBalance * 100f) + "%",
                "Gearing           " + (s.Gearing == 0 ? "PENDEK" : s.Gearing == 1 ? "STD" : "PANJANG"),
                "Steer sens        " + s.SteerSensitivity.ToString("0.0"),
                "Gigi              " + (s.AutoGear ? "AUTO" : "MANUAL"),
            };
            for (int i = 0; i < labels.Length; i++)
            {
                Rect row = new Rect(r.x + 14, r.y + 46 + i * 50, r.width - 28, 42);
                _setupRows[i] = row;
                Color old = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, 0.10f);
                GUI.DrawTexture(row, _round);
                GUI.color = new Color(0.85f, 0.08f, 0.10f, 0.9f);
                GUI.DrawTexture(new Rect(row.x, row.y, 5, row.height), _white);
                GUI.color = old;
                GUI.Label(new Rect(row.x + 16, row.y + 6, row.width - 30, 32), labels[i], _mid);
            }
        }
        bool SetupTap(Vector2 dp)
        {
            var s = Race.Player.Setup;
            for (int i = 0; i < _setupRows.Length; i++)
            {
                if (!_setupRows[i].Contains(dp)) continue;
                switch (i)
                {
                    case 0: s.Tcs = (s.Tcs + 1) % 4; break;
                    case 1: s.Aw = (s.Aw + 1) % 4; break;
                    case 2: s.Ebs = (s.Ebs + 1) % 4; break;
                    case 3: s.Pwr = (s.Pwr + 1) % 4; break;
                    case 4: s.BrakeBalance += 0.05f; if (s.BrakeBalance > 0.851f) s.BrakeBalance = 0.45f; break;
                    case 5: s.Gearing = (s.Gearing + 1) % 3; break;
                    case 6: s.SteerSensitivity += 0.2f; if (s.SteerSensitivity > 1.81f) s.SteerSensitivity = 0.6f; break;
                    case 7: s.AutoGear = !s.AutoGear; break;
                }
                s.ClampAll(); SaveSetup(s);
                Debug.Log("[ApexLean] setup TCS" + s.Tcs + " AW" + s.Aw + " EBS" + s.Ebs
                    + " PWR" + s.Pwr + " brake" + s.BrakeBalance.ToString("0.00")
                    + " gearing" + s.Gearing + " steer" + s.SteerSensitivity.ToString("0.0")
                    + " auto" + s.AutoGear);
                return true;
            }
            return false;
        }

        void DrawSpeedLines(float W, float H, float kmh)
        {
            // subtle radial speed streaks above 175 km/h (visual layer only)
            if (kmh < 175f) return;
            float a = Mathf.Clamp01((kmh - 175f) / 110f) * 0.30f;
            Color old = GUI.color;
            Vector2 c = new Vector2(W / 2f, H / 2f);
            for (int i = 0; i < 26; i++)
            {
                float ang = (i / 26f) * Mathf.PI * 2f + Mathf.Floor(Time.time * 9f) * 0.37f;
                if (Mathf.Abs(Mathf.Sin(ang)) < 0.25f) continue; // keep center clear
                Vector2 dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                Vector2 a0 = c + dir * new Vector2(W * 0.34f, H * 0.34f);
                for (int k = 0; k < 5; k++)
                {
                    Vector2 q = a0 + dir * (k * 16f);
                    GUI.color = new Color(1f, 1f, 1f, a * (1f - k / 5f));
                    GUI.DrawTexture(new Rect(q.x, q.y, 14f, 2.5f), _white);
                }
            }
            GUI.color = old;
        }
        static Color GripColor(float use)
        {
            return use < 0.75f ? new Color(0.15f, 0.85f, 0.35f)
                 : use < 0.95f ? new Color(1f, 0.8f, 0.1f) : new Color(1f, 0.2f, 0.15f);
        }

        void DrawSpeedo(Rect r)
        {
            // Broadcast dial: RPM arc segments green->yellow->red around a
            // huge italic gear, tabular km/h below, shift light top-left.
            // Matches preview-hud-unity-v2 layout (angular glass panel).
            var p = Race.Player;
            Panel(r, 0.68f); // translucent broadcast glass
            _shiftFlash = p.Rpm > 0.93f ? Mathf.PingPong(Time.time * 6f, 1f) : 0f;
            Vector2 c = new Vector2(r.x + r.width / 2f, r.y + r.height / 2f + 6f);
            float radius = Mathf.Min(r.width, r.height) * 0.40f;
            int seg = 36;
            for (int i = 0; i < seg; i++)
            {
                float f = (float)i / (seg - 1);
                float ang = (140f + f * 260f) * Mathf.Deg2Rad;
                bool lit = f <= p.Rpm;
                Color col = f < 0.62f ? new Color(0.15f, 0.85f, 0.35f)
                          : f < 0.85f ? new Color(1f, 0.8f, 0.1f) : new Color(1f, 0.15f, 0.15f);
                if (_shiftFlash > 0.5f && f >= 0.85f) col = Color.white;
                Vector2 pos = c + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * radius;
                Color old = GUI.color;
                GUI.color = lit ? col : new Color(1f, 1f, 1f, 0.16f);
                float sz = lit ? 15f : 10f;
                GUI.DrawTexture(new Rect(pos.x - sz / 2f, pos.y - sz / 2f, sz, sz), _dot);
                GUI.color = old;
            }
            GUI.Label(new Rect(c.x - 50, c.y - radius - 2, 100, 82), p.Gear.ToString(), _gear);
            GUI.Label(new Rect(c.x - 6, c.y + 18, 130, 50), p.SpeedKmh.ToString("0"), _big);
            GUI.Label(new Rect(c.x + 86, c.y + 42, 60, 24), "KM/H", _small);
            GUI.Label(new Rect(r.x + 14, r.y + 8, 90, 24), "SHIFT", _small);
            Color oc = GUI.color;
            GUI.color = p.Rpm > 0.93f ? Color.red : new Color(1f, 1f, 1f, 0.18f);
            GUI.DrawTexture(new Rect(r.x + 76, r.y + 8, 22, 22), _dot);
            GUI.color = oc;
            GUI.Label(new Rect(r.x + 14, r.y + r.height - 34, 290, 24),
                "LEAN " + Mathf.RoundToInt(Mathf.Abs(p.Lean) * Mathf.Rad2Deg) + " deg"
                + (p.OffTrack ? "  OFF" : p.Kerb ? "   KERB" : ""), _small);
            Bar(new Rect(r.x + 14, r.y + r.height - 12, r.width - 28, 6),
                Mathf.Abs(p.Lean) / 1.05f, new Color(0.85f, 0.08f, 0.10f));
        }

        void DrawMinimap(Rect r)
        {
            Panel(r, 0.68f); // translucent broadcast glass
            var pts = Race.Track.Points;
            if (pts.Count < 2) return;
            if (_mapTrack != Race.TrackId) // Stage E: cache bounds per track
            {
                _mapTrack = Race.TrackId;
                _mapMinX = _mapMinZ = float.MaxValue; _mapMaxX = _mapMaxZ = float.MinValue;
                foreach (float[] q in pts)
                {
                    _mapMinX = Mathf.Min(_mapMinX, q[0]); _mapMaxX = Mathf.Max(_mapMaxX, q[0]);
                    _mapMinZ = Mathf.Min(_mapMinZ, q[2]); _mapMaxZ = Mathf.Max(_mapMaxZ, q[2]);
                }
            }
            float minX = _mapMinX, maxX = _mapMaxX, minZ = _mapMinZ, maxZ = _mapMaxZ;
            System.Func<float, float, Vector2> map = (wx, wz) => new Vector2(
                r.x + 12 + (wx - minX) / Mathf.Max(maxX - minX, 1f) * (r.width - 24),
                r.y + 10 + (wz - minZ) / Mathf.Max(maxZ - minZ, 1f) * (r.height - 20));
            Color old = GUI.color;
            // track outline as connected segments (clean broadcast line)
            for (int i = 0; i < pts.Count; i += 3)
            {
                Vector2 a = map(pts[i][0], pts[i][2]);
                Vector2 b = map(pts[(i + 3) % pts.Count][0], pts[(i + 3) % pts.Count][2]);
                Vector2 d = b - a; float len = d.magnitude;
                if (len < 0.5f) continue;
                GUI.color = new Color(1f, 1f, 1f, 0.92f);
                int stamps = Mathf.Max(1, (int)(len / 2.5f));
                for (int k = 0; k <= stamps; k++)
                {
                    Vector2 q = a + d * (k / (float)stamps);
                    GUI.DrawTexture(new Rect(q.x - 2.2f, q.y - 2.2f, 4.4f, 4.4f), _dot);
                }
            }
            // rival dots
            for (int ri = 0; ri < Race.ActiveRivals; ri++)
            {
                var rv = Race.Rivals[ri];
                float rx, ry, rz, rh;
                Race.Track.Sample(rv.Dist, rv.Lat, out rx, out ry, out rz, out rh);
                Vector2 rp = map(rx, rz);
                GUI.color = new Color(0.75f, 0.80f, 0.90f, 0.95f);
                GUI.DrawTexture(new Rect(rp.x - 3.5f, rp.y - 3.5f, 7, 7), _dot);
            }
            Vector2 pp = map(Race.Player.X, Race.Player.Z);
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(pp.x - 6.5f, pp.y - 6.5f, 13, 13), _dot);
            GUI.color = new Color(1f, 0.12f, 0.14f);
            GUI.DrawTexture(new Rect(pp.x - 4.5f, pp.y - 4.5f, 9, 9), _dot);
            GUI.color = old;
        }

        string GapText()
        {
            float best = float.MinValue;
            for (int i = 0; i < Race.ActiveRivals; i++)
                best = Mathf.Max(best, Race.Rivals[i].Progress);
            if (Race.ActiveRivals == 0) return "TIME TRIAL - lawan waktu";
            if (Race.RaceState == RaceManager.State.Countdown)
                return "GRID P" + Race.PlayerPosition() + " - siap-siap!";
            float gapM = Race.PlayerProgress - best;
            return gapM >= 0 ? "LEADER +" + gapM.ToString("0") + " m"
                             : "GAP " + gapM.ToString("0") + " m";
        }
        static Color TireColor(float temp)
        {
            return temp < 65f ? new Color(0.3f, 0.6f, 1f)
                 : temp <= 112f ? new Color(0.15f, 0.85f, 0.35f) : new Color(1f, 0.3f, 0.2f);
        }
        static string Fmt(float t)
        {
            if (t < 0f) return "-";
            int m = (int)(t / 60f); float s = t - m * 60f;
            return m + ":" + s.ToString("00.000");
        }
    }
}
