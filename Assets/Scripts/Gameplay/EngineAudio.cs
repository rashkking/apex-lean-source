using UnityEngine;
namespace ApexLean.Gameplay
{
    /// Dynamic procedural audio (no samples): engine loop pitch/volume
    /// follow RPM+throttle, wind follows speed, tyre slide noise,
    /// brake squeal hint, shift blip, crash thud, countdown beeps.
    /// Buses by role (engine/wind/tyres/events) with modest levels so
    /// nothing clips on phone speakers. Starts only after first tap
    /// (WebGL autoplay policy).
    public sealed class EngineAudio : MonoBehaviour
    {
        public RaceManager Race;
        public bool Enabled = true; // settings AUDIO ON/OFF (persisted by HUD)
        AudioSource _engine, _wind, _slide, _events, _rain, _crowd;
        public int StingerCount; float _crowdSwell;
        static readonly float[] GrandstandDists = { 30f, 320f, 1500f };
        bool _started;
        int _lastGear = 1, _lastLights = 0; bool _wasRacing;
        bool _wasCrashed, _wasFinished;
        float _pitchS, _crackleT; System.Random _crackleRng = new System.Random(7);

        static AudioClip Loop(string name, System.Func<float, float> sample, int seconds = 1)
        {
            const int rate = 22050;
            int n = rate * seconds;
            var data = new float[n];
            for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(sample(i / (float)rate), -1f, 1f);
            // crossfade ends for click-free loop
            int fade = 512;
            for (int i = 0; i < fade; i++)
            {
                float f = i / (float)fade;
                data[i] = data[i] * f + data[n - fade + i] * (1f - f);
            }
            var clip = AudioClip.Create(name, n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
        static AudioClip OneShot(string name, float seconds,
                                 System.Func<float, float> sample)
        {
            const int rate = 22050;
            int n = (int)(rate * seconds);
            var data = new float[n];
            for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(sample(i / (float)rate), -1f, 1f);
            var clip = AudioClip.Create(name, n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
        AudioSource Src(AudioClip clip, bool loop, float vol)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.clip = clip; s.loop = loop; s.volume = 0f;
            s.playOnAwake = false; s.spatialBlend = 0f;
            if (loop) s.Play();
            return s;
        }

        public void EnsureStarted()
        {
            if (_started) return;
            _started = true;
            var rng = new System.Random(27);
            float ph = 0f;
            // engine: saw-ish harmonic stack at 55 Hz base, pitch-scaled
            _engine = Src(Loop("engine", t =>
            {
                float f = 55f;
                float v = 0f;
                for (int h = 1; h <= 6; h++)
                    v += Mathf.Sin(2f * Mathf.PI * f * h * t) / h;
                v += 0.35f * Mathf.Sin(2f * Mathf.PI * f * 0.5f * t);
                return v * 0.32f;
            }), true, 0f);
            _wind = Src(Loop("wind", t =>
            {
                ph = ph * 0.94f + ((float)rng.NextDouble() * 2f - 1f) * 0.06f;
                return ph * 2.4f;
            }, 2), true, 0f);
            _slide = Src(Loop("slide", t =>
                ((float)rng.NextDouble() * 2f - 1f) * 0.5f
                * (0.6f + 0.4f * Mathf.Sin(2f * Mathf.PI * 13f * t))), true, 0f);
            _events = Src(null, false, 0f);
            // Stage D rain: patter noise (highpassed-ish random ticks)
            float rainLp = 0f;
            _rain = Src(Loop("rain", t =>
            {
                float w = (float)rng.NextDouble() * 2f - 1f;
                rainLp = rainLp * 0.55f + w * 0.45f;
                return (w - rainLp) * 0.55f;
            }, 2), true, 0f);
            // Stage D crowd: slow-swelling band noise murmur
            float crowdLp = 0f;
            _crowd = Src(Loop("crowd", t =>
            {
                float w = (float)rng.NextDouble() * 2f - 1f;
                crowdLp = crowdLp * 0.92f + w * 0.08f;
                return crowdLp * 3.2f * (0.75f + 0.25f * Mathf.Sin(2f * Mathf.PI * 0.23f * t));
            }, 3), true, 0f);
            Debug.Log("[ApexLean] EngineAudio started (procedural)");
        }

        /// QA: headless cannot hear; verify code paths + source state.
        public string QaState()
        {
            if (!_started) return "audio=not-started";
            return "audio=" + (Enabled ? "on" : "off") + " enginePlaying=" + _engine.isPlaying
                + " engineVol=" + _engine.volume.ToString("0.00")
                + " enginePitch=" + _engine.pitch.ToString("0.00")
                + " windVol=" + _wind.volume.ToString("0.00")
                + " slideVol=" + _slide.volume.ToString("0.00")
                + " rainVol=" + _rain.volume.ToString("0.00")
                + " crowdVol=" + _crowd.volume.ToString("0.00")
                + " stingers=" + StingerCount;
        }
        void Beep(float freq, float dur, float vol)
        {
            if (!_started) return;
            _events.PlayOneShot(OneShot("beep", dur, t =>
                Mathf.Sin(2f * Mathf.PI * freq * t) * vol
                * Mathf.Clamp01(1f - t / dur)), 1f);
        }
        /// Stage D results/champion stinger: short original arpeggio.
        public void Stinger(bool champion)
        {
            if (!_started || !Enabled) return;
            StingerCount++;
            float[] notes = champion
                ? new[] { 523f, 659f, 784f, 1047f, 784f, 1047f }
                : new[] { 523f, 659f, 784f };
            float dur = champion ? 1.6f : 0.9f;
            _events.PlayOneShot(OneShot("stinger", dur, t =>
            {
                float v = 0f;
                for (int i = 0; i < notes.Length; i++)
                {
                    float lt = t - i * (champion ? 0.22f : 0.18f);
                    if (lt < 0f) continue;
                    v += Mathf.Sin(2f * Mathf.PI * notes[i] * lt)
                       * Mathf.Exp(-lt * 3.2f) * 0.20f;
                }
                return v;
            }), 1f);
            Debug.Log("[ApexLean] audio stinger champion=" + champion + " count=" + StingerCount);
        }
        void Crash()
        {
            var rng = new System.Random(99);
            float lp = 0f;
            _events.PlayOneShot(OneShot("crash", 0.7f, t =>
            {
                lp = lp * 0.82f + ((float)rng.NextDouble() * 2f - 1f) * 0.18f;
                return lp * 2.2f * Mathf.Exp(-t * 6f)
                     + Mathf.Sin(2f * Mathf.PI * 48f * t) * 0.5f * Mathf.Exp(-t * 9f);
            }), 0.9f);
        }

        void Update()
        {
            if (Race == null) return;
            if (!_started)
            {
                if (Input.GetMouseButtonDown(0) || Input.touchCount > 0) EnsureStarted();
                else return;
            }
            var p = Race.Player;
            if (!Enabled || Race.Paused)
            { _engine.volume = 0f; _wind.volume = 0f; _slide.volume = 0f;
              _rain.volume = 0f; _crowd.volume = 0f; return; }
            bool racing = Race.RaceState == RaceManager.State.Racing
                       || Race.RaceState == RaceManager.State.Countdown;
            float rpm = Mathf.Clamp01(p.Rpm);
            // Stage D engine LOAD: full throttle at low rpm = deeper,
            // louder growl (pitch sag + volume), not rpm-only
            float load = p.ThrottleIn * (1f - rpm * 0.45f)
                       * Mathf.Clamp01(p.AccelLong / 22f + 0.35f);
            float pitchT = 0.75f + rpm * 2.6f + p.ThrottleIn * 0.25f - load * 0.12f;
            _pitchS += (pitchT - _pitchS) * Mathf.Min(1f, Time.deltaTime * 14f);
            _engine.pitch = _pitchS;
            // overrun exhaust crackle: closed throttle, high rpm, braking
            _crackleT -= Time.deltaTime;
            if (racing && p.ThrottleIn < 0.08f && rpm > 0.45f && p.SpeedKmh > 70f
                && _crackleT <= 0f)
            {
                _crackleT = 0.05f + (float)_crackleRng.NextDouble() * 0.16f;
                Beep(90f + (float)_crackleRng.NextDouble() * 140f, 0.045f, 0.16f);
            }
            _engine.volume = racing ? 0.16f + p.ThrottleIn * 0.20f + rpm * 0.08f + load * 0.07f : 0.05f;
            // rain loop follows weather; crowd swells near grandstands
            _rain.volume = EnvConfig.WeatherIdx == 2 ? 0.13f : 0f;
            _rain.pitch = 0.9f + p.SpeedKmh / 600f;
            float lapLen = Mathf.Max(Race.Track.LapLength, 1f);
            float inLap = ((Race.PlayerDist % lapLen) + lapLen) % lapLen;
            float crowdTarget = 0.015f;
            foreach (float gd in GrandstandDists)
            {
                float dd = Mathf.Abs(inLap - gd);
                dd = Mathf.Min(dd, lapLen - dd);
                crowdTarget = Mathf.Max(crowdTarget,
                    0.11f * Mathf.Clamp01(1f - dd / 260f));
            }
            // extra grandstands at lap fractions (Stage A ExtraScenery)
            foreach (float fr in new[] { 0.30f, 0.48f, 0.66f, 0.84f })
            {
                float dd = Mathf.Abs(inLap - fr * lapLen);
                dd = Mathf.Min(dd, lapLen - dd);
                crowdTarget = Mathf.Max(crowdTarget,
                    0.09f * Mathf.Clamp01(1f - dd / 260f));
            }
            _crowdSwell += (crowdTarget - _crowdSwell) * Mathf.Min(1f, Time.deltaTime * 1.5f);
            _crowd.volume = racing || Race.RaceState == RaceManager.State.Finished
                ? _crowdSwell : _crowdSwell * 0.5f;
            _wind.pitch = 0.7f + p.SpeedKmh / 260f * 0.9f;
            _wind.volume = Mathf.Clamp01(p.SpeedKmh / 280f) * 0.20f;
            float slideAmt = p.Sliding ? 0.5f + p.Slide : p.Slide * 0.5f;
            if (p.BrakeIn > 0.6f && p.SpeedKmh > 60f && p.GripUseF > 0.9f)
                slideAmt = Mathf.Max(slideAmt, 0.35f); // brake squeal hint
            _slide.volume = racing ? Mathf.Clamp01(slideAmt) * 0.16f : 0f;
            _slide.pitch = 0.9f + p.SpeedKmh / 300f;
            if (p.Gear != _lastGear)
            {
                if (racing && p.SpeedKmh > 20f) Beep(p.Gear > _lastGear ? 880f : 620f, 0.07f, 0.10f);
                _lastGear = p.Gear;
            }
            if (p.Crashed && !_wasCrashed) Crash();
            _wasCrashed = p.Crashed;
            // countdown lights: beep per red light, high beep at GO
            int lights = Race.LightsLit;
            if (lights > _lastLights) Beep(660f, 0.16f, 0.22f);
            _lastLights = lights;
            if (Race.RaceState == RaceManager.State.Finished && !_wasFinished)
                Stinger(false); // champion stinger fired by bootstrap after record
            _wasFinished = Race.RaceState == RaceManager.State.Finished;
            bool nowRacing = Race.RaceState == RaceManager.State.Racing;
            if (nowRacing && !_wasRacing && Race.GoTimer > 0f) Beep(1320f, 0.35f, 0.24f);
            _wasRacing = nowRacing;
        }
    }
}
