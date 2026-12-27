using System.Collections.Generic;
using UnityEngine;
using ApexLean.Core;
using ApexLean.UI;
namespace ApexLean.Gameplay
{
    /// Builds the whole game at runtime (track/bikes from GLB, sun, camera,
    /// HUD) so the migration prototype needs only an empty scene with this
    /// component. Landscape forced; HD textures untouched (no compression
    /// downscale: glTFast imports originals, quality set to full).
    public sealed class GameBootstrap : MonoBehaviour
    {
        RaceManager _race; TouchControls _controls; RaceHud _hud; ChaseCamera _chase; EngineAudio _audio;
        Transform _playerRoot, _playerLean; RiderPose _playerPose; BikeAnimator _playerAnim;
        readonly List<Transform> _rivalRoots = new List<Transform>();
        readonly List<Transform> _rivalLeans = new List<Transform>();
        readonly List<RiderPose> _rivalPoses = new List<RiderPose>();
        readonly List<BikeAnimator> _rivalAnims = new List<BikeAnimator>();
        Transform _skyGroup;
        readonly TrackCenterline[] _tracks = new TrackCenterline[3];
        readonly Transform[] _sceneryRoots = new Transform[3];
        readonly Transform[] _skyGroups = new Transform[3];
        readonly float[] _rivalLeanDisp = new float[10]; // Stage F smoothed rival lean
        GameObject _playerBike, _playerRider;
        int _garageVersion = -1;
        float _testSteer, _testTimer; string _testMode = "gas"; // QA hook
        // keep primitive collider types from managed stripping (CreatePrimitive)
        static readonly System.Type[] KeepColliders = { typeof(SphereCollider), typeof(BoxCollider),
            typeof(CapsuleCollider), typeof(MeshCollider) };
        bool _ready;
        // Stage D environment / replay / ghost state
        Light _sun; Camera _cam;
        readonly Light[] _flood = new Light[2];
        ParticleSystem _rainPs, _sprayPs;
        Transform _rainRoot, _sprayRoot;
        bool _champRecorded;
        RaceManager.State _prevState = RaceManager.State.Menu;
        float _replayT, _tracksideAnchor = -9999f;
        readonly float[] _repDist = new float[10], _repLat = new float[10], _repSpeed = new float[10];
        Renderer[] _ghostRends; Material[][] _ghostOrigMats, _ghostMats;
        bool _ghostMatsOn;
        PerfManager _perf; // Stage E adaptive quality
        GameObject _rivalBikeTpl, _rivalRiderTpl; // Stage E shared rival templates

#if UNITY_WEBGL && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")]
        static extern void ApexHideLoading();
        [System.Runtime.InteropServices.DllImport("__Internal")]
        static extern void ApexSetLoading(string text);
#endif
        async void Start()
        {
            try { await StartAsync(); }
            catch (System.Exception e)
            {
                Debug.LogError("[ApexLean] bootstrap failed: " + e);
#if UNITY_WEBGL && !UNITY_EDITOR
                ApexHideLoading(); // never trap user behind 90% overlay
#endif
            }
        }
        async System.Threading.Tasks.Task StartAsync()
        {
            Screen.orientation = ScreenOrientation.LandscapeLeft;
            Application.targetFrameRate = 60;
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;

            var sunGo = new GameObject("Sun");
            var sun = sunGo.AddComponent<Light>(); _sun = sun;
            sun.type = LightType.Directional; sun.intensity = 1.65f; // Stage E bright daylight (reverted)
            sun.color = new Color(1f, 0.97f, 0.92f);
            sun.shadows = LightShadows.Soft; // real directional shadow + blob contact
            sun.shadowStrength = 0.55f; // Stage E soft shadow sun.shadowBias = 0.03f; sun.shadowNormalBias = 0.35f;
            QualitySettings.shadowCascades = 4;
            QualitySettings.shadowResolution = ShadowResolution.VeryHigh; // quality first, lag ok
            sunGo.transform.rotation = Quaternion.Euler(52f, -38f, 0f);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            // Stage E bright trilight ambient (user: revert dark grade)
            RenderSettings.ambientSkyColor = new Color(0.46f, 0.58f, 0.80f);
            RenderSettings.ambientEquatorColor = new Color(0.45f, 0.50f, 0.45f);
            RenderSettings.ambientGroundColor = new Color(0.30f, 0.35f, 0.25f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.53f, 0.71f, 0.95f);
            RenderSettings.fogStartDistance = 260f;
            RenderSettings.fogEndDistance = 1150f;
            QualitySettings.shadowDistance = 130f; // Stage E TINGGI tier

            var camGo = new GameObject("ChaseCamera");
            var cam = camGo.AddComponent<Camera>(); _cam = cam;
            cam.nearClipPlane = 0.3f; cam.farClipPlane = 1400f; // depth precision, less ribbon z-fight
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.21f, 0.47f, 0.87f); // Stage E sky blue
            // no grade/post: Stage E direct bright render (reverted)
            _chase = camGo.AddComponent<ChaseCamera>();

            _race = gameObject.AddComponent<RaceManager>();
            _controls = gameObject.AddComponent<TouchControls>();
            _hud = gameObject.AddComponent<RaceHud>();
            _hud.Race = _race; _hud.Controls = _controls;
            _audio = gameObject.AddComponent<EngineAudio>();
            _audio.Race = _race;
            RaceHud.LoadSetup(_race.Player.Setup); // persisted assists
            _hud.LoadSettings(); // mode / audio / camera (persisted)

            _tracks[0] = await LoadCenterlineAsync();
            _tracks[1] = CoastalTrack.Build(); // Stage C original coastal circuit
            _tracks[2] = MountainTrack.Build(); // Stage F original mountain circuit
            // Procedural environment from centerline (sky/asphalt/kerbs/
            // grass/trees/boards): track GLB rendered flat grey + black
            // sky in WebGL, so it is no longer loaded (also -20 MB).
            // Scenery per track built lazily, toggled on switch.
            _race.TrackId = _hud.SelectedTrack;
            _race.Track = _tracks[_race.TrackId];
            EnsureScenery(_race.TrackId);
            _skyGroup = _skyGroups[_race.TrackId];
            var player = await BuildBike(true, -1);
            _playerRoot = player.Item1; _playerLean = player.Item2; _playerPose = player.Item3; _playerAnim = player.Item4;
            for (int i = 0; i < 10; i++) // Stage B grid: 10 AI + player
            {
                var r = await BuildBike(false, i);
                _rivalRoots.Add(r.Item1); _rivalLeans.Add(r.Item2); _rivalPoses.Add(r.Item3); _rivalAnims.Add(r.Item4);
            }
            _race.RaceMode = (RaceManager.Mode)_hud.SelectedMode;
            _race.SetupGridPreview(); // menu backdrop = start grid
            _chase.Snap(_race.Player.Heading);
            BuildWeatherFx();
            ApplyEnvironment(); // Stage D siang/senja/malam + cuaca
            _perf = gameObject.AddComponent<PerfManager>(); // Stage E
            _perf.Cam = _cam; _perf.Sun = _sun; _perf.Rain = _rainPs;
            _perf.Spray = _sprayPs; _perf.Race = _race;
            _perf.Init();
            _perf.RegisterScenery(_sceneryRoots[_race.TrackId]);
            _ready = true;
            LoadPrivateMenuBg(); // no-op when file absent (public build)
#if UNITY_WEBGL && !UNITY_EDITOR
            ApexHideLoading(); // overlay stays until bikes/track really ready
#endif
            Debug.Log("[ApexLean] Unity prototype ready. made by king yarrr screen=" + Screen.width + "x" + Screen.height + " player=" + _race.Player.X + "," + _race.Player.Y + "," + _race.Player.Z + " heading=" + _race.Player.Heading);
        }

        async void LoadPrivateMenuBg()
        {
            try
            {
                string url = System.IO.Path.Combine(
                    Application.streamingAssetsPath, "private_menu_bg.jpg");
                using (var req = UnityEngine.Networking.UnityWebRequest.Get(url))
                {
                    var op = req.SendWebRequest();
                    while (!op.isDone) await System.Threading.Tasks.Task.Yield();
                    if (req.result == UnityEngine.Networking.UnityWebRequest.Result.Success)
                    {
                        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true);
                        if (tex.LoadImage(req.downloadHandler.data))
                            _hud.PrivateBg = tex;
                        Debug.Log("[ApexLean] private menu background loaded (personal build)");
                    }
                }
            }
            catch (System.Exception) { /* public build: studio backdrop */ }
        }

        async System.Threading.Tasks.Task<System.Tuple<Transform, Transform, RiderPose, BikeAnimator>> BuildBike(bool hero, int rivalIdx)
        {
            var root = new GameObject("BikeRoot").transform;
            var lean = new GameObject("LeanGroup").transform;
            lean.SetParent(root, false);
            // Hero: SuperGP v1 by SuperBiker (CC BY), Blender-cleaned in
            // supergp_hero.glb (debranded, wheel pivots front_wheel/
            // rear_wheel, forward +Z, ground y=0, length 2.03 m).
            // Lanjut stage: rivals clone the HERO bike + athletic human
            // rider (blob rival retired). Player builds first, so clones
            // share meshes/textures (decode once, no 10x texture memory);
            // HeroDetail repaints each rival its own colour/number.
            GameObject bike, rider;
            if (!hero && _playerBike != null)
            {
                bike = Instantiate(_playerBike, lean);
                rider = Instantiate(_playerRider, lean);
                bike.SetActive(true); rider.SetActive(true);
                bike.name = "supergp_hero.glb"; rider.name = "rider_hero.glb";
                // strip cloned player number plate; rival gets its own
                var plate = rider.transform.Find("rider_upper_anim/BackPlate27");
                if (plate == null)
                    foreach (var tr in rider.GetComponentsInChildren<Transform>(true))
                        if (tr.name == "BackPlate27") { plate = tr; break; }
                if (plate != null) Destroy(plate.gameObject);
                // player wheels were repivoted onto player lean by
                // BikeAnimator, so clone the spin pivots too
                if (_playerLean != null)
                    foreach (string wn in new[] { "front_wheel_spin", "rear_wheel_spin" })
                    {
                        var w = _playerLean.Find(wn);
                        if (w != null) Instantiate(w.gameObject, lean).name = wn;
                    }
            }
            else
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                ApexSetLoading("Loading motor + rider HD...");
#endif
                var bikeTask = GltfBikeLoader.LoadGlb("supergp_hero.glb", lean);
                var riderTask = GltfBikeLoader.LoadGlb("rider_hero.glb", lean);
                bike = await bikeTask; rider = await riderTask; // parallel fetch
                bike.transform.localScale = Vector3.one * 1.08f;
                rider.transform.localScale = Vector3.one * 1.15f;
            }
            if (hero) { _playerBike = bike; _playerRider = rider; }
            var blob = TrackScenery.BlobShadow(root);
            blob.localPosition = new Vector3(0.10f, 0.09f, 0f); // keep contact core under tyres, not detached blob
            var pose = lean.gameObject.AddComponent<RiderPose>();
            pose.Bind(rider.transform);
            HeroDetail.Apply(lean, bike, rider, hero, rivalIdx);
            var anim = lean.gameObject.AddComponent<BikeAnimator>();
            anim.Bind(lean, bike);
            return System.Tuple.Create(root, lean, pose, anim);
        }

        void EnsureScenery(int id)
        {
            if (_sceneryRoots[id] != null) return;
            Transform sky;
            _sceneryRoots[id] = TrackScenery.Build(_tracks[id], transform, id, out sky);
            _skyGroups[id] = sky;
        }
        /// Stage C: switch circuit (scenery toggle + centerline swap +
        /// grid preview reset). Minimap/AI/physics read Race.Track.
        public void SwitchTrack(int id)
        {
            id = Mathf.Clamp(id, 0, 2);
            EnsureScenery(id);
            for (int i = 0; i < 3; i++)
                if (_sceneryRoots[i] != null)
                    _sceneryRoots[i].gameObject.SetActive(i == id);
            // Stage E memory: destroy inactive track scenery (meshes/
            // materials/textures) instead of keeping both tracks alive;
            // rebuilt on switch back. Hero/rival GLBs stay (shared).
            for (int i = 0; i < 3; i++)
                if (i != id && _sceneryRoots[i] != null) UnloadScenery(i);
            _race.TrackId = id;
            _race.Track = _tracks[id];
            _skyGroup = _skyGroups[id];
            _race.RaceMode = (RaceManager.Mode)_hud.SelectedMode;
            _race.SetupGridPreview();
            _chase.Snap(_race.Player.Heading);
            if (_sun != null) ApplyEnvironment();
            if (_perf != null) _perf.RegisterScenery(_sceneryRoots[id]);
            Debug.Log("[ApexLean] SwitchTrack " + ProgressStore.TrackNames[id]
                + " lap=" + _race.Track.LapLength.ToString("0") + "m");
        }

        void UnloadScenery(int id)
        {
            var root = _sceneryRoots[id];
            var mats = new System.Collections.Generic.HashSet<Material>();
            var texs = new System.Collections.Generic.HashSet<Texture>();
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials)
                    if (m != null) { mats.Add(m); if (m.mainTexture != null) texs.Add(m.mainTexture); }
            int rends = root.GetComponentsInChildren<Renderer>(true).Length;
            Destroy(root.gameObject);
            foreach (var m in mats) Destroy(m);
            foreach (var t in texs) Destroy(t);
            _sceneryRoots[id] = null; _skyGroups[id] = null;
            TrackScenery.SkyMats[id] = null; TrackScenery.SunMats[id] = null;
            TrackScenery.HaloMats[id] = null; TrackScenery.CloudMats[id] = null;
            TrackScenery.AsphaltMats[id] = null; TrackScenery.LightHeadMats[id] = null;
            TrackScenery.SunDiscs[id] = null; TrackScenery.SunHalos[id] = null;
            Resources.UnloadUnusedAssets();
            Debug.Log("[ApexLean] scenery unloaded track=" + ProgressStore.TrackNames[id]
                + " renderers=" + rends + " materials=" + mats.Count
                + " textures=" + texs.Count);
        }
        public PerfManager Perf { get { return _perf; } }

        async System.Threading.Tasks.Task<TrackCenterline> LoadCenterlineAsync()
        {
            var track = new TrackCenterline();
            string path = System.IO.Path.Combine(Application.streamingAssetsPath, "centerline.json");
            string json;
            if (path.Contains("://"))
            {
                // WebGL StreamingAssets is a URL: fetch via UnityWebRequest
                // and await it BEFORE the race starts (empty centerline
                // caused remainder-by-zero in Track.Sample).
                using (var req = UnityEngine.Networking.UnityWebRequest.Get(path))
                {
                    var op = req.SendWebRequest();
                    while (!op.isDone) await System.Threading.Tasks.Task.Yield();
                    if (req.result != UnityEngine.Networking.UnityWebRequest.Result.Success)
                    {
                        Debug.LogError("[ApexLean] centerline fetch failed: " + req.error);
                        return track;
                    }
                    json = req.downloadHandler.text;
                }
            }
            else json = System.IO.File.ReadAllText(path);
            if (string.IsNullOrEmpty(json)) return track;
            // JsonUtility cannot parse jagged float[][]; parse numbers directly.
            var nums = System.Text.RegularExpressions.Regex.Matches(json, @"-?\d+\.\d+|-?\d+");
            if (nums.Count < 4) return track;
            track.Step = float.Parse(nums[0].Value, System.Globalization.CultureInfo.InvariantCulture);
            for (int i = 1; i + 2 < nums.Count; i += 3)
                track.Points.Add(new[]
                {
                    float.Parse(nums[i].Value, System.Globalization.CultureInfo.InvariantCulture),
                    float.Parse(nums[i + 1].Value, System.Globalization.CultureInfo.InvariantCulture),
                    -float.Parse(nums[i + 2].Value, System.Globalization.CultureInfo.InvariantCulture) // glTF right-handed -> Unity left-handed: mirror Z so centerline matches imported track
                });
            Debug.Log("[ApexLean] centerline points=" + track.Points.Count
                + " lap=" + track.LapLength.ToString("0") + "m");
            return track;
        }

        /// QA capture hook: arg "speedKmh,steer,dist" — places the player
        /// on the racing line at speed and holds steer+throttle ~6 s so
        /// headless captures show real deep lean (blind keyboard driving
        /// in SwiftShader just goes off-track). Not used by gameplay UI.
        /// Hero model showcase capture: front|side|back in studio,
        /// HUD hidden, for user correction before final.
        public void TestHero(string arg)
        {
            if (!_ready) return;
            _race.QuitToMenu();
            _hud.MenuScr = RaceHud.MenuScreen.Main;
            _hud.QaHideHud = true;
            Time.timeScale = 0f; _testTimer = 0f;
            var p = _race.Player;
            Vector3 pos = new Vector3(p.X, p.Y, p.Z);
            Vector3 fwd = new Vector3(Mathf.Sin(p.Heading), 0f, Mathf.Cos(p.Heading));
            Vector3 right = new Vector3(Mathf.Cos(p.Heading), 0f, -Mathf.Sin(p.Heading));
            if (arg == "front")
                _chase.transform.position = pos + fwd * 4.7f + right * 1.3f + Vector3.up * 1.15f;
            else if (arg == "side")
                _chase.transform.position = pos + right * 5.3f + Vector3.up * 1.0f;
            else
                _chase.transform.position = pos - fwd * 4.3f + right * 0.8f + Vector3.up * 1.35f;
            _chase.transform.LookAt(pos + Vector3.up * 0.62f);
            if (_cam != null) _cam.fieldOfView = 42f;
            Debug.Log("[ApexLean] TestHero " + arg);
        }

        public void TestLean(string arg)
        {
            if (!_ready) return;
            QaResetStageD();
            if (_race.TrackId != 0) { _hud.SelectedTrack = 0; SwitchTrack(0); }
            var parts = arg.Split(',');
            float kmh = float.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture);
            _testSteer = float.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
            float dist = parts.Length > 2 ? float.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture) : 0f;
            _race.StartRace();
            _audio.EnsureStarted(); // QA exercises audio code paths headless
            _race.Countdown = 0f; _race.RaceState = RaceManager.State.Racing;
            _race.PlacePlayerAtDist(dist);
            _race.PlayerDist = dist;
            _race.Player.SpeedKmh = kmh;
            _race.Player.Gear = kmh < 90 ? 2 : kmh < 140 ? 3 : kmh < 200 ? 4 : 5;
            _race.Player.Lean = 0f; _race.Player.LeanVel = 0f; _race.Player.Crashed = false;
            _testMode = parts.Length > 3 ? parts[3] : "gas";
            if (_testMode == "offtrack") // QA: place on gravel, Lat +9.5
            {
                float rx = Mathf.Cos(_race.Player.Heading), rz = -Mathf.Sin(_race.Player.Heading);
                _race.Player.X += rx * 9.5f; _race.Player.Z += rz * 9.5f;
                _race.Player.Lat = 9.5f; _race.Player.OffTrack = true;
            }
            _testTimer = _testMode == "brake" ? 0.9f : _testMode == "offtrack" ? 1.1f : 0.6f; Time.timeScale = 1f;
            _chase.Snap(_race.Player.Heading);
            Debug.Log("[ApexLean] TestLean kmh=" + kmh + " steer=" + _testSteer + " dist=" + dist);
        }


        /// Stage B QA capture hook (headless): arg = menu|setup|grid|
        /// race|pause|crash|results|wrongway|touch. Each sets a real
        /// game state through the same code paths as taps, logs
        /// STAGEBQA, freezes where a still frame is needed.
        public void TestStageB(string arg)
        {
            if (!_ready) return;
            QaResetStageD();
            if (_race.TrackId != 0) { _hud.SelectedTrack = 0; SwitchTrack(0); }
            Time.timeScale = 1f; _testTimer = 0f; _testMode = "gas"; _testSteer = 0f;
            _audio.EnsureStarted();
            switch (arg)
            {
                case "menu":
                    _race.QuitToMenu(); _chase.Snap(_race.Player.Heading);
                    break;
                case "setup":
                    _race.QuitToMenu(); _chase.Snap(_race.Player.Heading);
                    _hud.SimulateTapSetupRow(0); // TCS tap-change + save
                    _hud.SimulateTap(520f, 230f); // mode button tap (RACE 5 LAP, Stage D layout)
                    break;
                case "grid":
                    _race.StartRace(RaceManager.Mode.Quick);
                    _race.Countdown = 1.35f; // 3 red lights lit
                    _chase.Snap(_race.Player.Heading);
                    Time.timeScale = 0f;
                    break;
                case "race":
                case "pause":
                case "touch":
                    _race.StartRace(RaceManager.Mode.Quick);
                    _race.Countdown = 0f; _race.RaceState = RaceManager.State.Racing;
                    // dist 2150 = right-hander entry, steer matches corner
                    _race.PlacePlayerAtDist(2150f, 0f); _race.PlayerDist = 2150f;
                    _race.Player.SpeedKmh = 138f; _race.Player.Gear = 3;
                    _race.RaceTime = 64f; _race.LapTime = 64f;
                    float[] off = { 42f, 30f, 18f, 8f, -6f, -14f, -24f, -36f, -52f, -70f };
                    for (int i = 0; i < _race.Rivals.Length; i++)
                    {
                        _race.Rivals[i].Dist = 2150f + off[i];
                        _race.Rivals[i].Lat = (i % 2 == 0 ? -2.2f : 2.2f);
                        _race.Rivals[i].SpeedKmh = 128f + i * 2f;
                        _race.Rivals[i].LaunchDelay = 0f;
                    }
                    _chase.Snap(_race.Player.Heading);
                    if (arg == "race") { _testSteer = 0.85f; _testTimer = 0.55f; }
                    else if (arg == "pause") _race.SetPaused(true);
                    else // touch: multitouch combo gas+steer right held
                    {
                        _controls.QaInject(1.2f, true, false, 0.9f);
                        _testMode = "touch"; _testTimer = 0.8f;
                    }
                    break;
                case "crash":
                    _race.StartRace(RaceManager.Mode.Quick);
                    _race.Countdown = 0f; _race.RaceState = RaceManager.State.Racing;
                    _race.PlacePlayerAtDist(900f, 0f); _race.PlayerDist = 900f;
                    _race.Player.SpeedKmh = 145f; _race.Player.Gear = 4;
                    _race.Player.Lean = 0.95f;
                    _race.Player.Crashed = true; _race.BeginCrash();
                    _chase.Snap(_race.Player.Heading);
                    _testMode = "crash"; _testTimer = 0.55f;
                    break;
                case "wrongway":
                    _race.StartRace(RaceManager.Mode.Quick);
                    _race.Countdown = 0f; _race.RaceState = RaceManager.State.Racing;
                    _race.PlacePlayerAtDist(900f, 0f); _race.PlayerDist = 900f;
                    _race.Player.Heading += Mathf.PI; // facing backwards
                    _race.Player.SpeedKmh = 80f; _race.Player.Gear = 2;
                    _chase.Snap(_race.Player.Heading);
                    _testMode = "wrongway"; _testTimer = 0.35f;
                    break;
                case "results":
                    _race.QaForceResults();
                    _chase.Snap(_race.Player.Heading);
                    Time.timeScale = 0f;
                    break;
            }
            Debug.Log("[ApexLean] STAGEBQA " + arg + " " + _race.QaState()
                + " " + _hud.QaState() + " " + _controls.QaState()
                + " " + _audio.QaState());
        }

        /// Stage C QA capture hook: trackmenu|track2race|track2lean|
        /// garage|garage2|stats|leaderboard. Same paths as taps
        /// (SimulateTap on swatches/track buttons where practical).
        public void TestStageC(string arg)
        {
            if (!_ready) return;
            QaResetStageD();
            Time.timeScale = 1f; _testTimer = 0f; _testMode = "gas"; _testSteer = 0f;
            _audio.EnsureStarted();
            switch (arg)
            {
                case "trackmenu":
                    _hud.MenuScr = RaceHud.MenuScreen.Main;
                    if (_race.TrackId != 1) { _hud.SelectedTrack = 1; SwitchTrack(1); }
                    _race.QuitToMenu(); _chase.Snap(_race.Player.Heading);
                    Time.timeScale = 0f;
                    break;
                case "track2race":
                case "track2lean":
                    if (_race.TrackId != 1) { _hud.SelectedTrack = 1; SwitchTrack(1); }
                    _hud.MenuScr = RaceHud.MenuScreen.Main;
                    _race.StartRace(RaceManager.Mode.Quick);
                    _race.Countdown = 0f; _race.RaceState = RaceManager.State.Racing;
                    float dist = arg == "track2lean" ? 2860f : 850f;
                    _race.PlacePlayerAtDist(dist, 0f); _race.PlayerDist = dist;
                    _race.Player.SpeedKmh = arg == "track2lean" ? 118f : 165f;
                    _race.Player.Gear = arg == "track2lean" ? 3 : 4;
                    _race.RaceTime = 58f; _race.LapTime = 58f;
                    float[] off = { 40f, 28f, 16f, 7f, -6f, -14f, -24f, -36f, -52f, -70f };
                    for (int i = 0; i < _race.Rivals.Length; i++)
                    {
                        _race.Rivals[i].Dist = dist + off[i];
                        _race.Rivals[i].Lat = (i % 2 == 0 ? -2.2f : 2.2f);
                        _race.Rivals[i].SpeedKmh = 120f + i * 2f;
                        _race.Rivals[i].LaunchDelay = 0f;
                    }
                    _chase.Snap(_race.Player.Heading);
                    _testSteer = arg == "track2lean" ? 0.85f : 0f;
                    _testTimer = arg == "track2lean" ? 0.55f : 0.35f;
                    break;
                case "garage":
                case "garage2":
                    _race.QuitToMenu();
                    _hud.MenuScr = RaceHud.MenuScreen.Garage;
                    if (arg == "garage2")
                    {
                        // tap-path proof: livery BIRU, suit HITAM,
                        // helmet KUNING, number 99 via SimulateTap coords
                        _hud.SimulateTap(788 + 1 * 56 + 24, 82 + 24);
                        _hud.SimulateTap(788 + 2 * 56 + 24, 184 + 24);
                        _hud.SimulateTap(788 + 3 * 56 + 24, 286 + 24);
                        _hud.SimulateTap(788 + 4 * 74 + 33, 388 + 27);
                        _hud.GarageYaw = -2.2f; _hud.GarageZoom = 3.6f;
                    }
                    else { _hud.GarageYaw = 2.55f; _hud.GarageZoom = 4.6f; }
                    Time.timeScale = 0f;
                    break;
                case "stats":
                case "leaderboard":
                    // seed demo progress through the real store API so
                    // the capture shows populated tables (fresh install
                    // shows benchmarks + empty player rows)
                    ProgressStore.RecordLap(0, 0, 107.42f);
                    ProgressStore.RecordLap(0, 2, 105.87f);
                    ProgressStore.RecordLap(1, 0, 99.31f);
                    ProgressStore.RecordLap(1, 2, 98.04f);
                    if (ProgressStore.Races == 0)
                    {
                        ProgressStore.RecordRace(0, 0, 2, 107.42f);
                        ProgressStore.RecordRace(1, 1, 1, 99.31f);
                        ProgressStore.RecordRace(1, 0, 3, 100.12f);
                    }
                    _race.QuitToMenu();
                    _hud.MenuScr = RaceHud.MenuScreen.Stats;
                    _hud.StatsTrack = arg == "leaderboard" ? 1 : 0;
                    Time.timeScale = 0f;
                    break;
            }
            Debug.Log("[ApexLean] STAGECQA " + arg + " " + _race.QaState()
                + " " + _hud.QaState() + " races=" + ProgressStore.Races
                + " wins=" + ProgressStore.Wins + " points=" + ProgressStore.ChampPoints);
        }

        void QaResetStageD()
        {
            _hud.ReplayActive = false;
            _race.Qualifying = false; _race.ChampRound = -1;
            _race.CustomLaps = 0; _race.GridSlot = 9;
            EnvConfig.TimeIdx = 0; EnvConfig.WeatherIdx = 0;
            Difficulty.Idx = 1;
            ApplyEnvironment();
        }

        /// Stage D QA capture hook: champ|champion|senja|malam|hujan|
        /// qualifying|replay|difficulty. Seeds go through real APIs
        /// (ChampStore.RecordRound etc.), labelled QA in log.
        public void TestStageD(string arg)
        {
            if (!_ready) return;
            Time.timeScale = 1f; _testTimer = 0f; _testMode = "gas"; _testSteer = 0f;
            _audio.EnsureStarted();
            QaResetStageD();
            switch (arg)
            {
                case "champ":
                case "champion":
                {
                    // QA seed: play rounds through the real store API
                    ChampStore.StartSeason();
                    string[][] orders =
                    {
                        new[] { "BLU", "YOU", "YEL", "GRN", "PUR", "TEA", "ORG", "PNK", "WHT", "BLK", "LIM" },
                        new[] { "YOU", "GRN", "BLU", "YEL", "TEA", "PUR", "PNK", "ORG", "LIM", "WHT", "BLK" },
                        new[] { "YEL", "BLU", "YOU", "PUR", "GRN", "ORG", "TEA", "WHT", "PNK", "LIM", "BLK" },
                        new[] { "YOU", "BLU", "GRN", "YEL", "ORG", "PUR", "TEA", "PNK", "BLK", "LIM", "WHT" },
                        new[] { "GRN", "YOU", "BLU", "TEA", "YEL", "PUR", "ORG", "LIM", "PNK", "WHT", "BLK" },
                        new[] { "YOU", "YEL", "BLU", "GRN", "PUR", "TEA", "ORG", "PNK", "WHT", "BLK", "LIM" },
                    };
                    int rounds = arg == "champion" ? 6 : 3;
                    for (int i = 0; i < rounds; i++)
                        ChampStore.RecordRound(new List<string>(orders[i]));
                    if (_race.TrackId != 0) { _hud.SelectedTrack = 0; SwitchTrack(0); }
                    _race.QuitToMenu(); _chase.Snap(_race.Player.Heading);
                    _hud.MenuScr = RaceHud.MenuScreen.Championship;
                    Time.timeScale = 0f;
                    break;
                }
                case "senja":
                case "malam":
                case "hujan":
                case "qualifying":
                {
                    int track = arg == "senja" ? 1 : 0;
                    if (_race.TrackId != track) { _hud.SelectedTrack = track; SwitchTrack(track); }
                    EnvConfig.TimeIdx = arg == "senja" ? 1 : arg == "malam" ? 2 : 0;
                    EnvConfig.WeatherIdx = arg == "hujan" ? 2 : 0;
                    ApplyEnvironment();
                    _hud.MenuScr = RaceHud.MenuScreen.Main;
                    if (arg == "qualifying")
                    {
                        _race.Qualifying = true; _race.CustomLaps = 3; _race.GridSlot = 9;
                    }
                    _race.StartRace(RaceManager.Mode.Quick);
                    _race.Countdown = 0f; _race.RaceState = RaceManager.State.Racing;
                    float dist = arg == "senja" ? 2860f : 2150f;
                    _race.PlacePlayerAtDist(dist, 0f); _race.PlayerDist = dist;
                    _race.Player.SpeedKmh = arg == "hujan" ? 118f : 132f;
                    _race.Player.Gear = 3;
                    _race.RaceTime = 58f; _race.LapTime = 58f;
                    if (arg == "qualifying") { _race.BestLap = 104.21f; _race.Lap = 2; }
                    float[] off = { 40f, 28f, 16f, 7f, -6f, -14f, -24f, -36f, -52f, -70f };
                    for (int i = 0; i < _race.Rivals.Length; i++)
                    {
                        _race.Rivals[i].Dist = dist + off[i];
                        _race.Rivals[i].Lat = (i % 2 == 0 ? -2.2f : 2.2f);
                        _race.Rivals[i].SpeedKmh = 120f + i * 2f;
                        _race.Rivals[i].LaunchDelay = 0f;
                    }
                    _chase.Snap(_race.Player.Heading);
                    _testSteer = 0.85f;
                    _testTimer = arg == "hujan" ? 0.8f : 0.55f;
                    break;
                }
                case "replay":
                {
                    if (_race.TrackId != 0) { _hud.SelectedTrack = 0; SwitchTrack(0); }
                    _hud.MenuScr = RaceHud.MenuScreen.Main;
                    _race.StartRace(RaceManager.Mode.Quick);
                    _race.Countdown = 0f; _race.RaceState = RaceManager.State.Racing;
                    _race.PlacePlayerAtDist(900f, 0f); _race.PlayerDist = 900f;
                    _race.Player.SpeedKmh = 150f; _race.Player.Gear = 4;
                    float[] off = { 34f, 22f, 12f, 4f, -8f, -16f, -26f, -38f, -54f, -72f };
                    for (int i = 0; i < _race.Rivals.Length; i++)
                    {
                        _race.Rivals[i].Dist = 900f + off[i];
                        _race.Rivals[i].Lat = (i % 2 == 0 ? -2.2f : 2.2f);
                        _race.Rivals[i].SpeedKmh = 138f + i * 2f;
                        _race.Rivals[i].LaunchDelay = 0f;
                    }
                    // QA: record 14 s of real sim (autopilot-lite steering)
                    for (int i = 0; i < 14 * 60; i++)
                    {
                        float lookAhead = Mathf.Clamp(16f + _race.Player.SpeedKmh / 3.6f * 0.62f, 24f, 68f);
                        float x, y, z, th;
                        _race.Track.Sample(_race.PlayerDist + lookAhead, 0f, out x, out y, out z, out th);
                        float desired = Mathf.Atan2(x - _race.Player.X, z - _race.Player.Z);
                        float dh = Mathf.DeltaAngle(_race.Player.Heading * Mathf.Rad2Deg,
                            desired * Mathf.Rad2Deg) * Mathf.Deg2Rad;
                        float steer = Mathf.Clamp(dh * 3f - _race.Player.LeanVel * 0.22f, -1f, 1f);
                        float target = 250f;
                        for (float look = 20f; look <= 200f; look += 20f)
                        {
                            float curv = Mathf.Abs(_race.Track.CurvatureAt(_race.PlayerDist + look));
                            if (curv < 0.0008f) continue;
                            float cornerV = Mathf.Sqrt(9.81f * Mathf.Tan(0.80f) / curv) * 3.6f;
                            float cv = cornerV / 3.6f;
                            float reach = Mathf.Sqrt(Mathf.Max(cv * cv + 2f * 7.5f * look, 0f)) * 3.6f;
                            target = Mathf.Min(target, Mathf.Max(cornerV, reach));
                        }
                        _race.Tick(1f / 60f, _race.Player.SpeedKmh < target - 4f,
                            _race.Player.SpeedKmh > target + 2f, steer);
                    }
                    _race.RaceState = RaceManager.State.Finished;
                    _race.PlayerFinishTime = _race.OfficialTime;
                    _hud.ReplayActive = true; _hud.ReplayPlaying = false;
                    _hud.ReplayCamTrackside = true;
                    _replayT = Mathf.Min(9f, ReplayStore.Duration * 0.65f);
                    _tracksideAnchor = -9999f;
                    Time.timeScale = 0f;
                    break;
                }
                case "difficulty":
                {
                    if (_race.TrackId != 0) { _hud.SelectedTrack = 0; SwitchTrack(0); }
                    Difficulty.Idx = 2; Difficulty.Save(); // LEGEND chip proof
                    _race.QuitToMenu(); _chase.Snap(_race.Player.Heading);
                    _hud.MenuScr = RaceHud.MenuScreen.Main;
                    Time.timeScale = 0f;
                    break;
                }
            }
            Debug.Log("[ApexLean] STAGEDQA " + arg + " " + _race.QaState()
                + " " + _hud.QaState() + " " + _audio.QaState()
                + " replayFrames=" + ReplayStore.Frames.Count
                + " replayDur=" + ReplayStore.Duration.ToString("0.0")
                + " champPts=" + ChampStore.Points("YOU")
                + " champNext=" + ChampStore.NextRound);
        }

        /// Stage E QA hook: menu|race|pause|perfauto|env:track,time,wx|
        /// setperf:N|settrack:N|tap:x,y|qalog. Captures use manual
        /// TINGGI (SwiftShader would auto-drop tier; device AUTO is
        /// exercised separately in perfauto + bug sweep).
        public void TestStageE(string arg)
        {
            if (!_ready) return;
            _hud.QaHideHud = false;
            _audio.EnsureStarted();
            if (arg.StartsWith("tap:"))
            {
                var xy = arg.Substring(4).Split(',');
                _hud.SimulateTap(float.Parse(xy[0], System.Globalization.CultureInfo.InvariantCulture),
                                 float.Parse(xy[1], System.Globalization.CultureInfo.InvariantCulture));
                QaLog(); return;
            }
            if (arg == "qalog") { QaLog(); return; }
            if (arg.StartsWith("setperf:"))
            {
                PerfConfig.ModeIdx = int.Parse(arg.Substring(8)); PerfConfig.Save();
                if (_perf != null) _perf.ApplyMode();
                QaLog(); return;
            }
            if (arg.StartsWith("settrack:"))
            {
                int t = int.Parse(arg.Substring(9));
                _hud.SelectedTrack = t; SwitchTrack(t); QaLog(); return;
            }
            Time.timeScale = 1f; _testTimer = 0f; _testMode = "gas"; _testSteer = 0f;
            QaResetStageD();
            PerfConfig.ModeIdx = arg == "perfauto" || arg == "pause" ? 0 : 1;
            if (_perf != null) _perf.ApplyMode();
            if (arg == "menu")
            {
                if (_race.TrackId != 0) { _hud.SelectedTrack = 0; SwitchTrack(0); }
                _hud.MenuScr = RaceHud.MenuScreen.Main;
                _race.QuitToMenu(); _chase.Snap(_race.Player.Heading);
                Time.timeScale = 0f;
            }
            else if (arg == "race" || arg == "pause" || arg == "perfauto"
                     || arg.StartsWith("env:"))
            {
                int track = 0, time = 0, wx = 0;
                if (arg.StartsWith("env:"))
                {
                    var f = arg.Substring(4).Split(',');
                    track = int.Parse(f[0]); time = int.Parse(f[1]); wx = int.Parse(f[2]);
                }
                if (_race.TrackId != track) { _hud.SelectedTrack = track; SwitchTrack(track); }
                EnvConfig.TimeIdx = time; EnvConfig.WeatherIdx = wx;
                ApplyEnvironment();
                _hud.MenuScr = RaceHud.MenuScreen.Main;
                _race.StartRace(RaceManager.Mode.Quick);
                _race.Countdown = 0f; _race.RaceState = RaceManager.State.Racing;
                float dist = track == 1 ? 2860f : track == 2 ? 1370f : 2150f;
                _race.PlacePlayerAtDist(dist, 0f); _race.PlayerDist = dist;
                _race.Player.SpeedKmh = wx == 2 ? 118f : 138f; _race.Player.Gear = 3;
                _race.RaceTime = 58f; _race.LapTime = 58f;
                float[] off = { 40f, 28f, 16f, 7f, -6f, -14f, -24f, -36f, -52f, -70f };
                for (int i = 0; i < _race.Rivals.Length; i++)
                {
                    _race.Rivals[i].Dist = dist + off[i];
                    _race.Rivals[i].Lat = (i % 2 == 0 ? -2.2f : 2.2f);
                    _race.Rivals[i].SpeedKmh = 120f + i * 2f;
                    _race.Rivals[i].LaunchDelay = 0f;
                }
                _chase.Snap(_race.Player.Heading);
                if (arg == "pause") { _race.SetPaused(true); Time.timeScale = 0f; }
                else if (arg == "perfauto") { _testTimer = 0f; } // normal tick, rivals racing
                else { _testSteer = 0.85f; _testTimer = wx == 2 ? 2.4f : 1.7f; } // pacing cap: sim runs slower than wall clock headless
            }
            QaLog();
        }
        public void QaLog()
        {
            Debug.Log("[ApexLean] STAGEEQA " + _race.QaState() + " " + _hud.QaState()
                + " " + (_perf != null ? _perf.QaState() : "perf=none")
                + " scenery0=" + (_sceneryRoots[0] != null)
                + " scenery1=" + (_sceneryRoots[1] != null)
                + " scenery2=" + (_sceneryRoots[2] != null)
                + " timeScale=" + Time.timeScale);
        }


        /// Stage F QA hook: menu|track3|track3senja|rival|sprint|sprintresults.
        /// menu = Kabut Puncak + SPRINT selected; track3 = mountain race
        /// at the tight corner (dist 1370, R~70m); rival = Jerez corner
        /// placement that used to read tangled; sprint = sprint grid.
        public void TestStageF(string arg)
        {
            if (!_ready) return;
            _audio.EnsureStarted();
            Time.timeScale = 1f; _testTimer = 0f; _testMode = "gas"; _testSteer = 0f;
            QaResetStageD();
            PerfConfig.ModeIdx = 1; // TINGGI for captures
            if (_perf != null) _perf.ApplyMode();
            if (arg == "menu")
            {
                _hud.SelectedTrack = 2; SwitchTrack(2);
                _hud.SelectedMode = 4; // SPRINT highlighted
                _hud.MenuScr = RaceHud.MenuScreen.Main;
                _race.QuitToMenu(); _chase.Snap(_race.Player.Heading);
                Time.timeScale = 0f;
            }
            else if (arg == "sprintresults")
            {
                _hud.SelectedTrack = 2; SwitchTrack(2);
                _hud.SelectedMode = 4;
                _race.QaForceResults();
                _race.RaceMode = RaceManager.Mode.Sprint; // display/points path
                _race.TotalLaps = SprintConfig.Laps;
                _chase.Snap(_race.Player.Heading);
                Time.timeScale = 0f;
            }
            else if (arg == "sprint")
            {
                _hud.SelectedTrack = 2; SwitchTrack(2);
                _hud.SelectedMode = 4;
                _hud.MenuScr = RaceHud.MenuScreen.Main;
                _race.GridSlot = SprintConfig.DrawGridSlot(2);
                _race.StartRace(RaceManager.Mode.Sprint);
                _race.Countdown = 1.35f; // lights lit on sprint grid
                _chase.Snap(_race.Player.Heading);
                Time.timeScale = 0f;
            }
            else // track3 | track3senja | rival
            {
                int track = arg == "rival" ? 0 : 2;
                if (_race.TrackId != track) { _hud.SelectedTrack = track; SwitchTrack(track); }
                EnvConfig.TimeIdx = arg == "track3senja" ? 1 : 0;
                EnvConfig.WeatherIdx = 0;
                ApplyEnvironment();
                _hud.MenuScr = RaceHud.MenuScreen.Main;
                _hud.SelectedMode = 0;
                _race.StartRace(RaceManager.Mode.Quick);
                _race.Countdown = 0f; _race.RaceState = RaceManager.State.Racing;
                float dist = track == 2 ? 1370f : 2150f;
                _race.PlacePlayerAtDist(dist, 0f); _race.PlayerDist = dist;
                _race.Player.SpeedKmh = track == 2 ? 112f : 138f; _race.Player.Gear = 3;
                _race.RaceTime = 58f; _race.LapTime = 58f;
                float[] off = { 40f, 28f, 16f, 7f, -6f, -14f, -24f, -36f, -52f, -70f };
                for (int i = 0; i < _race.Rivals.Length; i++)
                {
                    _race.Rivals[i].Dist = dist + off[i];
                    _race.Rivals[i].Lat = (i % 2 == 0 ? -2.2f : 2.2f);
                    _race.Rivals[i].SpeedKmh = 112f + i * 2f;
                    _race.Rivals[i].LaunchDelay = 0f;
                    _rivalLeanDisp[i] = 0f; // prove smoothing settles, no snap
                }
                _chase.Snap(_race.Player.Heading);
                _testSteer = 0.85f; _testTimer = 1.7f;
            }
            Debug.Log("[ApexLean] STAGEFQA " + arg + " " + _race.QaState()
                + " " + _hud.QaState()
                + " rivalLeanDeg=" + (_rivalLeanDisp[3] * Mathf.Rad2Deg).ToString("0")
                + " scenery2=" + (_sceneryRoots[2] != null));
        }

        // ---------- Stage D environment ----------
        void BuildWeatherFx()
        {
            for (int i = 0; i < 2; i++)
            {
                var go = new GameObject("Floodlight" + i);
                _flood[i] = go.AddComponent<Light>();
                _flood[i].type = LightType.Spot;
                _flood[i].spotAngle = 58f; _flood[i].range = 110f;
                _flood[i].intensity = 2.4f;
                _flood[i].color = new Color(0.92f, 0.96f, 1f);
                _flood[i].shadows = LightShadows.None;
                _flood[i].enabled = false;
            }
            // rain: stretched streak particles in a box around the player
            _rainRoot = new GameObject("Rain").transform;
            _rainPs = _rainRoot.gameObject.AddComponent<ParticleSystem>();
            var rm = _rainPs.main;
            rm.maxParticles = 1100; rm.startLifetime = 0.85f;
            rm.startSpeed = 0f; rm.startSize = 0.045f;
            rm.simulationSpace = ParticleSystemSimulationSpace.World;
            rm.startColor = new Color(0.75f, 0.85f, 1f, 0.55f);
            var rem = _rainPs.emission; rem.rateOverTime = 850f;
            var rshape = _rainPs.shape;
            rshape.shapeType = ParticleSystemShapeType.Box;
            rshape.scale = new Vector3(38f, 6f, 38f);
            var rvel = _rainPs.velocityOverLifetime;
            rvel.enabled = true;
            rvel.y = new ParticleSystem.MinMaxCurve(-23f);
            rvel.x = new ParticleSystem.MinMaxCurve(2.5f);
            var rrend = _rainPs.GetComponent<ParticleSystemRenderer>();
            rrend.renderMode = ParticleSystemRenderMode.Stretch;
            rrend.lengthScale = 7f; rrend.velocityScale = 0.06f;
            var rainMat = new Material(Shader.Find("Sprites/Default"));
            rainMat.color = new Color(0.75f, 0.85f, 1f, 0.55f);
            rrend.sharedMaterial = rainMat;
            _rainPs.Stop();
            // rear-wheel spray in rain
            _sprayRoot = new GameObject("Spray").transform;
            _sprayPs = _sprayRoot.gameObject.AddComponent<ParticleSystem>();
            var sm = _sprayPs.main;
            sm.maxParticles = 500; sm.startLifetime = 0.65f;
            sm.startSpeed = 5.5f; sm.startSize = 0.22f;
            sm.simulationSpace = ParticleSystemSimulationSpace.World;
            sm.startColor = new Color(0.9f, 0.94f, 1f, 0.32f);
            var sem = _sprayPs.emission; sem.rateOverTime = 0f;
            var sshape = _sprayPs.shape;
            sshape.shapeType = ParticleSystemShapeType.Cone;
            sshape.angle = 24f; sshape.radius = 0.16f;
            var ssol = _sprayPs.sizeOverLifetime; ssol.enabled = true;
            ssol.size = new ParticleSystem.MinMaxCurve(1f,
                new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(1f, 2.6f)));
            var srend = _sprayPs.GetComponent<ParticleSystemRenderer>();
            var sprayMat = new Material(Shader.Find("Sprites/Default"));
            sprayMat.color = new Color(0.9f, 0.94f, 1f, 0.32f);
            srend.sharedMaterial = sprayMat;
            _sprayPs.Play();
        }

        /// Siang/senja/malam x cerah/mendung/hujan: sun, ambient, fog,
        /// sky gradient (+stars at night), sun/moon disc, clouds, wet
        /// asphalt gloss, floodlights, rain particles. Grip is physics
        /// (EnvConfig.Grip -> MotorcyclePhysics.WeatherGrip), not cosmetic.
        public void ApplyEnvironment()
        {
            EnvConfig.Load();
            int time = EnvConfig.TimeIdx, wx = EnvConfig.WeatherIdx;
            Color sunCol, ambSky, ambEq, ambGnd, fog, bg, horizon, mid, zenith, cloud, disc;
            float sunInt, fogA, fogB, shadowStr;
            Vector3 sunRot, discPos; float discScale, haloA;
            if (time == 0)
            {
                sunCol = new Color(1f, 0.97f, 0.92f); sunInt = 1.65f;
                sunRot = new Vector3(52f, -38f, 0f);
                ambSky = new Color(0.46f, 0.58f, 0.80f); ambEq = new Color(0.45f, 0.50f, 0.45f);
                ambGnd = new Color(0.30f, 0.35f, 0.25f);
                fog = new Color(0.62f, 0.78f, 0.97f); fogA = 330f; fogB = 1250f;
                bg = new Color(0.21f, 0.47f, 0.87f);
                horizon = new Color(0.62f, 0.80f, 1.00f); mid = new Color(0.20f, 0.52f, 0.95f);
                zenith = new Color(0.08f, 0.34f, 0.86f);
                cloud = new Color(0.96f, 0.96f, 0.98f, 0.88f);
                disc = new Color(1f, 0.95f, 0.80f); discPos = new Vector3(-420f, 520f, 560f);
                discScale = 70f; haloA = 0.10f; shadowStr = 0.62f;
            }
            else if (time == 1) // senja
            {
                sunCol = new Color(1f, 0.52f, 0.26f); sunInt = 1.45f;
                sunRot = new Vector3(13f, -68f, 0f);
                ambSky = new Color(0.38f, 0.30f, 0.52f); ambEq = new Color(0.46f, 0.32f, 0.24f);
                ambGnd = new Color(0.22f, 0.16f, 0.13f);
                fog = new Color(0.90f, 0.53f, 0.34f); fogA = 300f; fogB = 1120f;
                bg = new Color(0.85f, 0.44f, 0.30f);
                horizon = new Color(1f, 0.60f, 0.28f); mid = new Color(0.84f, 0.36f, 0.42f);
                zenith = new Color(0.20f, 0.19f, 0.48f);
                cloud = new Color(1f, 0.62f, 0.52f, 0.90f);
                disc = new Color(1f, 0.52f, 0.22f); discPos = new Vector3(-680f, 110f, 430f);
                discScale = 120f; haloA = 0.18f; shadowStr = 0.55f;
            }
            else // malam floodlight
            {
                sunCol = new Color(0.75f, 0.85f, 1f); sunInt = 0.70f;
                sunRot = new Vector3(58f, -20f, 0f);
                ambSky = new Color(0.22f, 0.28f, 0.48f); ambEq = new Color(0.18f, 0.20f, 0.32f);
                ambGnd = new Color(0.09f, 0.10f, 0.14f);
                fog = new Color(0.06f, 0.09f, 0.18f); fogA = 260f; fogB = 980f;
                bg = new Color(0.03f, 0.05f, 0.12f);
                horizon = new Color(0.12f, 0.18f, 0.36f); mid = new Color(0.05f, 0.09f, 0.24f);
                zenith = new Color(0.01f, 0.02f, 0.09f);
                cloud = new Color(0.28f, 0.33f, 0.48f, 0.85f);
                disc = new Color(0.90f, 0.94f, 1f); discPos = new Vector3(390f, 540f, -430f);
                discScale = 52f; haloA = 0.08f; shadowStr = 0.40f;
            }
            if (wx == 1) // mendung
            {
                sunInt *= 0.45f; shadowStr *= 0.45f;
                sunCol = Color.Lerp(sunCol, new Color(0.75f, 0.78f, 0.82f), 0.7f);
                fog = Color.Lerp(fog, new Color(0.55f, 0.58f, 0.63f), 0.75f);
                fogA = Mathf.Min(fogA, 220f); fogB = Mathf.Min(fogB, 820f);
                bg = Color.Lerp(bg, new Color(0.52f, 0.56f, 0.62f), 0.75f);
                horizon = Color.Lerp(horizon, new Color(0.68f, 0.70f, 0.74f), 0.8f);
                mid = Color.Lerp(mid, new Color(0.50f, 0.54f, 0.60f), 0.8f);
                zenith = Color.Lerp(zenith, new Color(0.34f, 0.38f, 0.45f), 0.8f);
                cloud = new Color(0.42f, 0.45f, 0.50f, 0.97f);
                disc = Color.Lerp(disc, new Color(0.6f, 0.62f, 0.65f), 0.85f);
                haloA *= 0.3f;
                ambSky *= 0.85f; ambEq *= 0.85f;
            }
            else if (wx == 2) // hujan ringan
            {
                sunInt *= 0.35f; shadowStr *= 0.35f;
                sunCol = Color.Lerp(sunCol, new Color(0.65f, 0.70f, 0.78f), 0.75f);
                fog = Color.Lerp(fog, new Color(0.42f, 0.47f, 0.55f), 0.8f);
                fogA = Mathf.Min(fogA, 150f); fogB = Mathf.Min(fogB, 640f);
                bg = Color.Lerp(bg, new Color(0.40f, 0.45f, 0.52f), 0.8f);
                horizon = Color.Lerp(horizon, new Color(0.55f, 0.59f, 0.65f), 0.85f);
                mid = Color.Lerp(mid, new Color(0.40f, 0.44f, 0.51f), 0.85f);
                zenith = Color.Lerp(zenith, new Color(0.26f, 0.30f, 0.37f), 0.85f);
                cloud = new Color(0.32f, 0.35f, 0.40f, 0.98f);
                disc = Color.Lerp(disc, new Color(0.5f, 0.53f, 0.57f), 0.9f);
                haloA *= 0.2f;
                ambSky *= 0.8f; ambEq *= 0.8f;
            }
            _sun.intensity = sunInt; _sun.color = sunCol;
            _sun.transform.rotation = Quaternion.Euler(sunRot);
            _sun.shadowStrength = shadowStr;
            RenderSettings.ambientSkyColor = ambSky;
            RenderSettings.ambientEquatorColor = ambEq;
            RenderSettings.ambientGroundColor = ambGnd;
            if (_race != null && _race.TrackId == 2 && time == 0 && wx == 0)
            { fogA = 220f; fogB = 980f; fog = new Color(0.62f, 0.76f, 0.94f); } // Kabut Puncak mist, bright
            RenderSettings.fogColor = fog;
            RenderSettings.fogStartDistance = fogA;
            RenderSettings.fogEndDistance = fogB;
            if (_cam != null) _cam.backgroundColor = bg;
            // sky gradient texture (+stars on clear night)
            var skyTex = new Texture2D(256, 256, TextureFormat.RGBA32, false);
            var cols = new Color[256 * 256];
            var rng = new System.Random(27);
            for (int y = 0; y < 256; y++)
            {
                float f = y / 255f; // sphere v: 0.5 = horizon/equator
                Color c = f < 0.5f
                    ? Color.Lerp(fog, horizon, Mathf.SmoothStep(0.30f, 0.5f, f))
                    : f < 0.68f
                    ? Color.Lerp(horizon, mid, Mathf.SmoothStep(0.5f, 0.68f, f))
                    : Color.Lerp(mid, zenith, Mathf.SmoothStep(0.68f, 1.0f, f));
                for (int x = 0; x < 256; x++)
                {
                    Color px = c;
                    if (time == 2 && wx == 0 && f > 0.68f && rng.NextDouble() > 0.9985)
                        px = new Color(0.95f, 0.97f, 1f);
                    cols[y * 256 + x] = px;
                }
            }
            skyTex.SetPixels(cols); skyTex.Apply();
            skyTex.wrapMode = TextureWrapMode.Clamp;
            for (int i = 0; i < 3; i++)
            {
                if (TrackScenery.SkyMats[i] != null)
                {
                    var old = TrackScenery.SkyMats[i].mainTexture;
                    TrackScenery.SkyMats[i].mainTexture = skyTex;
                    if (old != null && old != skyTex && old.width == 256) Destroy(old);
                }
                if (TrackScenery.SunMats[i] != null) TrackScenery.SunMats[i].color = disc;
                if (TrackScenery.HaloMats[i] != null)
                    TrackScenery.HaloMats[i].color = new Color(disc.r, disc.g, disc.b, haloA);
                if (TrackScenery.CloudMats[i] != null) TrackScenery.CloudMats[i].color = cloud;
                if (TrackScenery.SunDiscs[i] != null)
                {
                    TrackScenery.SunDiscs[i].localPosition = discPos;
                    TrackScenery.SunDiscs[i].localScale = Vector3.one * discScale;
                }
                if (TrackScenery.SunHalos[i] != null)
                {
                    TrackScenery.SunHalos[i].localPosition = discPos;
                    TrackScenery.SunHalos[i].localScale = Vector3.one * discScale * 3.4f; // soft glow
                }
                if (TrackScenery.AsphaltMats[i] != null)
                {
                    // wet asphalt: darker + glossy reflections
                    TrackScenery.AsphaltMats[i].SetFloat("_Glossiness",
                        wx == 2 ? 0.85f : wx == 1 ? 0.45f : 0.32f);
                    TrackScenery.AsphaltMats[i].color = wx == 2
                        ? new Color(0.66f, 0.69f, 0.74f)
                        : wx == 1 ? new Color(0.92f, 0.93f, 0.95f) : Color.white;
                }
                if (TrackScenery.LightHeadMats[i] != null)
                    TrackScenery.LightHeadMats[i].color = time == 2
                        ? new Color(2.2f, 2.2f, 2.0f)
                        : time == 1 || wx == 2 ? new Color(1.35f, 1.20f, 0.95f)
                        : new Color(0.92f, 0.93f, 0.95f);
            }
            for (int i = 0; i < 2; i++)
                if (_flood[i] != null) _flood[i].enabled = time == 2;
            if (_rainPs != null)
            {
                if (wx == 2 && !_rainPs.isPlaying) _rainPs.Play();
                else if (wx != 2 && _rainPs.isPlaying) _rainPs.Stop();
            }
            if (_race != null) _race.Player.WeatherGrip = EnvConfig.Grip;
            Debug.Log("[ApexLean] environment " + EnvConfig.Label
                + " grip=" + EnvConfig.Grip.ToString("0.00")
                + " sunInt=" + sunInt.ToString("0.00")
                + " fog=" + fogA.ToString("0") + "-" + fogB.ToString("0")
                + " flood=" + (time == 2) + " rain=" + (wx == 2));
        }

        void StartFromHud()
        {
            Time.timeScale = 1f;
            _hud.ReplayActive = false;
            if (_hud.PendingStart == RaceHud.StartKind.Champ)
            {
                if (!ChampStore.Active || ChampStore.Finished) ChampStore.StartSeason();
                int round = Mathf.Clamp(ChampStore.NextRound, 0, ChampStore.Calendar.Length - 1);
                var def = ChampStore.Calendar[round];
                if (_race.TrackId != def.Track)
                { _hud.SelectedTrack = def.Track; SwitchTrack(def.Track); }
                EnvConfig.TimeIdx = def.Time; EnvConfig.WeatherIdx = def.Weather;
                ApplyEnvironment(); // round env, not saved as menu preference
                _race.Qualifying = false; _race.ChampRound = round;
                _race.CustomLaps = def.Laps;
                _race.GridSlot = QualiStore.SlotFor(def.Track);
                if (QualiStore.HasFor(def.Track)) QualiStore.Consume();
                _champRecorded = false;
                _race.StartRace(RaceManager.Mode.Quick);
            }
            else if (_hud.PendingStart == RaceHud.StartKind.Quali)
            {
                _race.Qualifying = true; _race.ChampRound = -1;
                _race.CustomLaps = 3; _race.GridSlot = 9;
                _race.StartRace(RaceManager.Mode.Quick);
            }
            else
            {
                _race.Qualifying = false; _race.ChampRound = -1; _race.CustomLaps = 0;
                var mode = (RaceManager.Mode)_hud.SelectedMode;
                bool gridMode = mode == RaceManager.Mode.Quick || mode == RaceManager.Mode.Race
                    || mode == RaceManager.Mode.Sprint;
                _race.GridSlot = mode == RaceManager.Mode.Sprint
                    ? SprintConfig.DrawGridSlot(_race.TrackId) // quali slot or drawn P3..P9
                    : gridMode ? QualiStore.SlotFor(_race.TrackId) : 9;
                if (QualiStore.HasFor(_race.TrackId) && gridMode)
                    QualiStore.Consume();
                if (mode == RaceManager.Mode.Sprint)
                    Debug.Log("[ApexLean] SPRINT start track=" + ProgressStore.TrackNames[_race.TrackId]
                        + " laps=" + SprintConfig.Laps + " grid=P" + _race.GridSlot);
                _race.StartRace(mode);
            }
            _chase.Snap(_race.Player.Heading);
        }

        void SetGhostMats(bool on)
        {
            if (_rivalRoots.Count == 0) return;
            if (_ghostRends == null)
            {
                _ghostRends = _rivalRoots[0].GetComponentsInChildren<Renderer>(true);
                _ghostOrigMats = new Material[_ghostRends.Length][];
                _ghostMats = new Material[_ghostRends.Length][];
                for (int i = 0; i < _ghostRends.Length; i++)
                {
                    _ghostOrigMats[i] = _ghostRends[i].sharedMaterials;
                    _ghostMats[i] = new Material[_ghostOrigMats[i].Length];
                    for (int j = 0; j < _ghostOrigMats[i].Length; j++)
                    {
                        var m = _ghostOrigMats[i][j] != null
                            ? new Material(_ghostOrigMats[i][j]) : null;
                        if (m != null)
                        {
                            Color c = m.HasProperty("_Color") ? m.color : Color.white;
                            m.color = new Color(c.r, c.g, c.b, 0.32f);
                            if (m.HasProperty("_Mode"))
                            {
                                m.SetFloat("_Mode", 3f);
                                m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                                m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                                m.SetInt("_ZWrite", 0);
                                m.DisableKeyword("_ALPHATEST_ON");
                                m.EnableKeyword("_ALPHABLEND_ON");
                                m.renderQueue = 3000;
                            }
                        }
                        _ghostMats[i][j] = m;
                    }
                }
            }
            if (_ghostMatsOn == on) return;
            _ghostMatsOn = on;
            for (int i = 0; i < _ghostRends.Length; i++)
                _ghostRends[i].sharedMaterials = on ? _ghostMats[i] : _ghostOrigMats[i];
            Debug.Log("[ApexLean] TT ghost materials on=" + on);
        }

        void Update()
        {
            if (!_ready) return;
            // settings apply live (audio on/off, camera distance)
            _audio.Enabled = _hud.AudioOn;
            _chase.Distance = _hud.CamIdx == 0 ? 3.25f : _hud.CamIdx == 1 ? 3.85f : 4.55f;
            _chase.Height = _hud.CamIdx == 0 ? 1.45f : _hud.CamIdx == 1 ? 1.62f : 1.80f;
            if (_hud.TrackChanged)
            {
                _hud.TrackChanged = false;
                SwitchTrack(_hud.SelectedTrack);
            }
            if (_garageVersion != GarageConfig.Version && _playerBike != null)
            {
                _garageVersion = GarageConfig.Version;
                HeroDetail.ApplyGarage(_playerLean, _playerBike, _playerRider);
            }
            if (_hud.EnvChanged) { _hud.EnvChanged = false; ApplyEnvironment(); }
            if (_hud.PerfChanged) { _hud.PerfChanged = false; if (_perf != null) _perf.ApplyMode(); }
            if (_hud.StartRequested)
            {
                _hud.StartRequested = false;
                StartFromHud();
            }
            if (_hud.RestartRequested)
            {
                _hud.RestartRequested = false; Time.timeScale = 1f;
                _hud.ReplayActive = false;
                if (_champRecorded) _race.ChampRound = -1; // rerun is a fun run, no double points
                _champRecorded = false;
                _race.StartRace(_race.RaceMode);
                _chase.Snap(_race.Player.Heading);
            }
            if (_hud.MenuRequested)
            {
                _hud.MenuRequested = false; Time.timeScale = 1f;
                _hud.ReplayActive = false;
                _race.Qualifying = false; _race.ChampRound = -1;
                _race.CustomLaps = 0; _race.GridSlot = 9;
                EnvConfig.Reload(); ApplyEnvironment(); // restore menu env pref
                _race.RaceMode = (RaceManager.Mode)_hud.SelectedMode;
                _race.QuitToMenu();
                _chase.Snap(_race.Player.Heading);
            }
            if (_hud.ReplayRequested)
            {
                _hud.ReplayRequested = false;
                if (ReplayStore.Has)
                {
                    _hud.ReplayActive = true; _hud.ReplayPlaying = true;
                    _replayT = 0f; _tracksideAnchor = -9999f;
                    Debug.Log("[ApexLean] replay start frames=" + ReplayStore.Frames.Count
                        + " duration=" + ReplayStore.Duration.ToString("0.0") + "s");
                }
            }
            if (_hud.ReplayExitRequested)
            {
                _hud.ReplayExitRequested = false; _hud.ReplayActive = false;
                Debug.Log("[ApexLean] replay exit t=" + _replayT.ToString("0.0"));
            }
            // championship record on finish transition (once per round)
            if (_race.RaceState == RaceManager.State.Finished
                && _prevState != RaceManager.State.Finished
                && _race.ChampRound >= 0 && !_champRecorded)
            {
                _champRecorded = true;
                var codes = new List<string>();
                foreach (var row in _race.BuildResults()) codes.Add(row.Code);
                ChampStore.RecordRound(codes);
                if (ChampStore.Finished) _audio.Stinger(true);
            }
            _prevState = _race.RaceState;
            if (_controls.GearUpPressed && _race.Player.Gear < 6) _race.Player.Gear++;
            if (_controls.GearDownPressed && _race.Player.Gear > 1) _race.Player.Gear--;
            if (_testTimer > 0f)
            {
                _testTimer -= Time.deltaTime;
                bool braking = _testMode == "brake";
                if (_testMode == "touch")
                    _race.Tick(Time.deltaTime, _controls.Throttle, _controls.Brake, _controls.Steer);
                else if (_testMode == "crash" || _testMode == "wrongway")
                    _race.Tick(Time.deltaTime, false, false, 0f);
                else
                    _race.Tick(Time.deltaTime, !braking, braking, _testSteer);
                if (_testTimer <= 0f)
                {
                    Time.timeScale = 0f; // QA freeze frame
                    var pp = _race.Player;
                    Debug.Log("[ApexLean] ANIMQA mode=" + _testMode + " kmh=" + pp.SpeedKmh.ToString("0")
                        + " leanDeg=" + (pp.Lean * Mathf.Rad2Deg).ToString("0")
                        + " wheelDegF=" + _playerAnim.WheelDegF.ToString("0")
                        + " wheelRadS=" + _playerAnim.WheelRadPerSecF.ToString("0.0")
                        + " forkYawDeg=" + _playerAnim.ForkYawDeg.ToString("0.0")
                        + " diveM=" + _playerAnim.DiveMeters.ToString("0.000")
                        + " footDab=" + _playerPose.FootDab.ToString("0.00")
                        + " loadF=" + pp.LoadF.ToString("0.00")
                        + " pitchDeg=" + (pp.Pitch * Mathf.Rad2Deg).ToString("0.0")
                        + " stoppie=" + pp.Stoppie.ToString("0.00")
                        + " gripUseF=" + pp.GripUseF.ToString("0.00")
                        + " gripUseR=" + pp.GripUseR.ToString("0.00")
                        + " slide=" + pp.Slide.ToString("0.00")
                        + " wheelie=" + pp.Wheelie.ToString("0.00")
                        + " shake=" + pp.Shake.ToString("0.00")
                        + " offTrack=" + pp.OffTrack + " " + _audio.QaState());
                    Debug.Log("[ApexLean] STAGEBQA freeze " + _race.QaState()
                        + " " + _controls.QaState() + " kmh=" + pp.SpeedKmh.ToString("0")
                        + " leanDeg=" + (pp.Lean * Mathf.Rad2Deg).ToString("0")
                        + " crashLeanDeg=" + (_race.CrashLean * Mathf.Rad2Deg).ToString("0"));
                }
            }
            else if (!_hud.ReplayActive)
                _race.Tick(Time.deltaTime, _controls.Throttle, _controls.Brake, _controls.Steer);

            var p = _race.Player;
            Vector3 pos = new Vector3(p.X, p.Y, p.Z);
            float dispHeading = p.Heading, dispLean = p.Crashed ? _race.CrashLean : p.Lean;
            float dispSpeed = p.SpeedKmh, dispDist = _race.PlayerDist;
            if (_hud.ReplayActive && ReplayStore.Has)
            {
                if (_hud.ReplayPlaying)
                {
                    _replayT += Time.unscaledDeltaTime * RaceHud.ReplaySpeeds[_hud.ReplaySpeedIdx];
                    if (_replayT >= ReplayStore.Duration)
                    { _replayT = ReplayStore.Duration; _hud.ReplayPlaying = false; }
                }
                _hud.ReplayTime = _replayT; _hud.ReplayDuration = ReplayStore.Duration;
                ReplayStore.Sample(_replayT, out pos, out dispHeading, out dispLean,
                    out dispSpeed, out dispDist, _repDist, _repLat, _repSpeed);
            }
            float launch = _race.RaceState == RaceManager.State.Countdown
                ? 0.35f + p.ThrottleIn * 0.65f
                : _race.RaceState == RaceManager.State.Racing && _race.RaceTime < 1.8f
                    ? Mathf.Clamp01(1f - _race.RaceTime / 1.8f) : 0f;
            _playerPose.CrashAmt = p.Crashed ? Mathf.Clamp01(p.SpeedKmh / 90f) : 0f;
            _playerPose.LaunchAmt = _hud.ReplayActive ? 0f : launch;
            _playerPose.WobbleAmt = 0f;
            PlaceBike(_playerRoot, _playerLean, _playerPose, _playerAnim, pos, dispHeading,
                dispLean, _hud.ReplayActive ? 0f : p.Pitch, dispSpeed, p.ThrottleIn,
                p.BrakeIn, _testTimer > 0f || Time.timeScale == 0f ? _testSteer : _controls.Steer, p.Rpm, p.SuspF, p.SuspR, p.LoadF);
            if (p.Shake > 0.05f && !_hud.ReplayActive) _chase.Trauma = Mathf.Max(_chase.Trauma, p.Shake * 0.55f);
            if (_hud.ReplayActive && _hud.ReplayCamTrackside)
            {
                // trackside replay cam (exception to single chase cam,
                // replay only): fixed beside track, re-anchors as bike passes
                if (dispDist > _tracksideAnchor + 48f || dispDist < _tracksideAnchor - 8f)
                    _tracksideAnchor = dispDist - 18f;
                float cx2, cy2, cz2, ch2;
                _race.Track.Sample(_tracksideAnchor + 44f, 13.5f, out cx2, out cy2, out cz2, out ch2);
                _chase.transform.position = new Vector3(cx2, cy2 + 2.8f, cz2);
                _chase.transform.LookAt(pos + Vector3.up * 0.7f);
                if (_cam != null) _cam.fieldOfView = 34f; // broadcast telephoto
            }
            else if (!_hud.QaHideHud) _chase.Follow(pos, dispHeading, dispLean, dispSpeed,
                _hud.ReplayActive ? Time.unscaledDeltaTime : Time.deltaTime);
            // weather fx follow + floodlights aim at track ahead
            if (_rainRoot != null) _rainRoot.position = pos + Vector3.up * 13f;
            if (_sprayRoot != null)
            {
                Vector3 fwd2 = new Vector3(Mathf.Sin(dispHeading), 0f, Mathf.Cos(dispHeading));
                _sprayRoot.position = pos - fwd2 * 0.85f + Vector3.up * 0.25f;
                _sprayRoot.rotation = Quaternion.LookRotation(-fwd2 + Vector3.up * 0.55f);
                var sem = _sprayPs.emission;
                sem.rateOverTime = EnvConfig.WeatherIdx == 2 && dispSpeed > 35f
                    && _race.RaceState == RaceManager.State.Racing
                    ? (_perf != null ? _perf.SprayRate : 160f) * Mathf.Clamp01(dispSpeed / 180f) : 0f;
            }
            if (EnvConfig.TimeIdx == 2)
            {
                Vector3 fwd3 = new Vector3(Mathf.Sin(dispHeading), 0f, Mathf.Cos(dispHeading));
                Vector3 right3 = new Vector3(Mathf.Cos(dispHeading), 0f, -Mathf.Sin(dispHeading));
                for (int i = 0; i < 2; i++)
                {
                    if (_flood[i] == null) continue;
                    _flood[i].transform.position = pos + fwd3 * (i == 0 ? 6f : 34f)
                        + right3 * (i == 0 ? -17f : 17f) + Vector3.up * 17f;
                    _flood[i].transform.LookAt(pos + fwd3 * 22f);
                }
            }
            if (_race.RaceState == RaceManager.State.Menu
                && _hud.MenuScr == RaceHud.MenuScreen.Garage)
            {
                float ang = p.Heading + _hud.GarageYaw;
                Vector3 off = new Vector3(Mathf.Sin(ang), 0f, Mathf.Cos(ang)) * _hud.GarageZoom;
                _chase.transform.position = pos + off + Vector3.up * 1.15f;
                // aim right of bike so it sits left, clear of garage panel
                Vector3 perp = new Vector3(Mathf.Cos(ang), 0f, -Mathf.Sin(ang));
                _chase.transform.LookAt(pos - perp * 1.15f + Vector3.up * 0.62f);
            }
            if ((_testMode == "side" || _testMode == "back") && Time.timeScale == 0f)
            {
                Vector3 right = new Vector3(Mathf.Cos(p.Heading), 0f, -Mathf.Sin(p.Heading));
                Vector3 fwd = new Vector3(Mathf.Sin(p.Heading), 0f, Mathf.Cos(p.Heading));
                if (_testMode == "side")
                {
                    _chase.transform.position = pos + right * 4.2f + Vector3.up * 0.95f;
                    _chase.transform.LookAt(pos + Vector3.up * 0.62f);
                }
                else // back: close rear 3/4 for rider/plate correction
                {
                    _chase.transform.position = pos - fwd * 3.1f + right * 0.55f + Vector3.up * 1.35f;
                    _chase.transform.LookAt(pos + Vector3.up * 0.72f);
                }
            }
            if (_skyGroup != null) _skyGroup.position = pos; // sun/clouds follow, never reach horizon edge
            bool ghostOn = !_hud.ReplayActive
                && _race.RaceMode == RaceManager.Mode.TimeTrial
                && (_race.RaceState == RaceManager.State.Racing
                    || _race.RaceState == RaceManager.State.Countdown)
                && ReplayStore.HasGhost(_race.TrackId);
            SetGhostMats(ghostOn);
            int visibleRivals = _hud.ReplayActive ? _race.Rivals.Length
                : _race.RaceState == RaceManager.State.Menu
                ? 0 // studio menu: hero bike+rider alone center spotlight
                : Mathf.Max(_race.ActiveRivals, ghostOn ? 1 : 0);
            for (int i = 0; i < _rivalRoots.Count && i < _race.Rivals.Length; i++)
            {
                bool vis = i < visibleRivals;
                if (_hud.ReplayActive && _repDist[i] < -9000f) vis = false;
                if (_rivalRoots[i].gameObject.activeSelf != vis)
                    _rivalRoots[i].gameObject.SetActive(vis);
                if (!vis) continue;
                RivalAI r = _race.Rivals[i];
                float x, y, z, heading;
                float rDist = _hud.ReplayActive ? _repDist[i] : r.Dist;
                float rLat = _hud.ReplayActive ? _repLat[i] : r.Lat;
                float rSpeed = _hud.ReplayActive ? _repSpeed[i] : r.SpeedKmh;
                _race.Track.Sample(rDist, rLat, out x, out y, out z, out heading);
                Vector3 rPos = new Vector3(x, y, z);
                float rl;
                if (ghostOn && i == 0)
                {
                    float inLap = _race.PlayerDist - _race.PlayerStartDist
                        - (_race.Lap - 1) * _race.Track.LapLength;
                    Vector3 gPos; float gHead, gLean;
                    if (ReplayStore.GhostAt(_race.TrackId, inLap, out gPos, out gHead, out gLean))
                    { rPos = gPos; heading = gHead; rl = gLean; rSpeed = p.SpeedKmh; }
                    else rl = 0f;
                }
                else
                {
                    // Stage F: averaged curvature + 48deg cap + smoothing
                    // (instant sample snapped sign at apex exit = tangled rival)
                    // AI physical lean state (spring-damper in RivalAI)
                    rl = _hud.ReplayActive
                        ? RivalLean.Target(_race.Track, rDist, rSpeed) : r.Lean;
                    _rivalLeanDisp[i] = rl;
                    if (r.Wobble > 0f && !_hud.ReplayActive)
                        rl += Mathf.Sin(Time.time * 22f + i * 2.1f) * 0.07f * Mathf.Min(r.Wobble, 1f);
                }
                _rivalPoses[i].CrashAmt = 0f;
                _rivalPoses[i].LaunchAmt = _hud.ReplayActive ? 0f : launch;
                _rivalPoses[i].WobbleAmt = _hud.ReplayActive ? 0f : Mathf.Clamp01(r.Wobble);
                PlaceBike(_rivalRoots[i], _rivalLeans[i], _rivalPoses[i], _rivalAnims[i],
                    rPos, heading, rl, 0f, rSpeed,
                    r.Braking && !_hud.ReplayActive ? 0.1f : 0.75f,
                    r.Braking && !_hud.ReplayActive ? 0.85f : 0f,
                    Mathf.Clamp(rl, -1f, 1f), 0.65f, 0f, 0f, 0.5f);
            }
        }

        void PlaceBike(Transform root, Transform leanG, RiderPose pose, BikeAnimator anim,
            Vector3 pos, float heading, float lean, float pitch, float speedKmh, float drive,
            float brakeIn, float steer, float rpm, float suspF, float suspR, float loadF)
        {
            root.position = pos;
            root.rotation = Quaternion.Euler(0f, heading * Mathf.Rad2Deg, 0f);
            // Unity: lean right = negative Z roll (top tilts toward +X right)
            leanG.localRotation = Quaternion.Euler(pitch * Mathf.Rad2Deg, 0f, -lean * Mathf.Rad2Deg);
            float dt = _race != null && _race.Paused ? 0f : Time.deltaTime; // pause freezes anim too
            if (pose != null) pose.Apply(lean, speedKmh, drive, brakeIn, steer, dt);
            if (anim != null) anim.Apply(dt, speedKmh, steer, brakeIn, drive,
                rpm, suspF, suspR, loadF, lean);
        }
    }
}
