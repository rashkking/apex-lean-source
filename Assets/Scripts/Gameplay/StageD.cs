using System.Collections.Generic;
using UnityEngine;
using ApexLean.Core;
namespace ApexLean.Gameplay
{
    /// Stage D: championship season, weather/time-of-day, difficulty,
    /// qualifying grid, full replay recording/playback + TT ghost.
    /// All original/debranded. Persisted via PlayerPrefs (WebGL-safe).
    public static class EnvConfig
    {
        // time: 0 siang, 1 senja, 2 malam (floodlight)
        // weather: 0 cerah, 1 mendung, 2 hujan ringan
        public static readonly string[] TimeNames = { "SIANG", "SENJA", "MALAM" };
        public static readonly string[] WeatherNames = { "CERAH", "MENDUNG", "HUJAN RINGAN" };
        public static readonly float[] GripScale = { 1.0f, 0.92f, 0.78f };
        public static int TimeIdx, WeatherIdx;
        public static int Version;
        static bool _loaded;
        public static float Grip { get { return GripScale[Mathf.Clamp(WeatherIdx, 0, 2)]; } }
        public static void Load()
        {
            if (_loaded) return; _loaded = true;
            TimeIdx = Mathf.Clamp(PlayerPrefs.GetInt("env_time", 0), 0, 2);
            WeatherIdx = Mathf.Clamp(PlayerPrefs.GetInt("env_weather", 0), 0, 2);
        }
        public static void Save()
        {
            PlayerPrefs.SetInt("env_time", TimeIdx);
            PlayerPrefs.SetInt("env_weather", WeatherIdx);
            PlayerPrefs.Save(); Version++;
            Debug.Log("[ApexLean] env time=" + TimeNames[TimeIdx]
                + " weather=" + WeatherNames[WeatherIdx] + " grip=" + Grip.ToString("0.00"));
        }
        public static void Reload() { _loaded = false; Load(); Version++; }
        public static string Label
        { get { return TimeNames[TimeIdx] + " - " + WeatherNames[WeatherIdx]; } }
    }

    public static class Difficulty
    {
        public static readonly string[] Names = { "ROOKIE", "PRO", "LEGEND" };
        public static readonly float[] Pace = { 0.935f, 1.0f, 1.045f };
        public static readonly float[] Aggression = { 0.55f, 1.0f, 1.40f };
        public static readonly float[] MistakeScale = { 1.7f, 1.0f, 0.5f };
        public static int Idx = 1; // PRO = Stage B/C balance, regression-safe
        static bool _loaded;
        public static void Load()
        {
            if (_loaded) return; _loaded = true;
            Idx = Mathf.Clamp(PlayerPrefs.GetInt("difficulty_idx", 1), 0, 2);
        }
        public static void Save()
        {
            PlayerPrefs.SetInt("difficulty_idx", Idx); PlayerPrefs.Save();
            Debug.Log("[ApexLean] difficulty=" + Names[Idx]
                + " pace=" + Pace[Idx].ToString("0.000")
                + " aggression=" + Aggression[Idx].ToString("0.00"));
        }
        /// Scale a fresh grid. PRO is identity (Stage B/C numbers kept).
        public static void Apply(RivalAI[] rivals)
        {
            // Idx loaded once by HUD settings; do not reload here
            // (would overwrite an explicitly set level).
            for (int i = 0; i < rivals.Length; i++)
            {
                rivals[i].Skill *= Pace[Idx];
                rivals[i].Overtake = Mathf.Clamp(rivals[i].Overtake * Aggression[Idx], 0.1f, 1.4f);
                rivals[i].Defend = Mathf.Clamp(rivals[i].Defend * Aggression[Idx], 0.1f, 1.4f);
                rivals[i].Mistake *= MistakeScale[Idx];
                rivals[i].LaunchDelay *= Idx == 0 ? 1.6f : Idx == 2 ? 0.55f : 1f;
            }
        }
    }

    /// Championship: 6-round season alternating tracks/laps/time/
    /// weather. Points 25..5 for P1..P11 (same table as ProgressStore).
    /// Standings = player + 10 rivals, persisted, save/resume/reset.
    public static class ChampStore
    {
        public static string Prefix = "champ_"; // tests override + clear
        public struct Round
        {
            public string Name; public int Track, Laps, Time, Weather;
        }
        public static readonly Round[] Calendar =
        {
            new Round { Name = "GP PEMBUKA",    Track = 0, Laps = 3, Time = 0, Weather = 0 },
            new Round { Name = "GP PANTAI",     Track = 1, Laps = 3, Time = 1, Weather = 0 },
            new Round { Name = "GP KABUT",      Track = 2, Laps = 3, Time = 0, Weather = 1 },
            new Round { Name = "GP MALAM",      Track = 1, Laps = 3, Time = 2, Weather = 0 },
            new Round { Name = "GP HUJAN",      Track = 0, Laps = 3, Time = 1, Weather = 2 },
            new Round { Name = "GP FINAL",      Track = 2, Laps = 5, Time = 0, Weather = 0 },
        };
        static readonly int[] PointsTable = { 25, 20, 16, 13, 11, 10, 9, 8, 7, 6, 5 };
        public static readonly string[] Codes =
            { "YOU", "BLU", "YEL", "GRN", "PUR", "TEA", "ORG", "PNK", "WHT", "BLK", "LIM" };
        public static int PointsFor(int pos1)
        { return pos1 >= 1 && pos1 <= PointsTable.Length ? PointsTable[pos1 - 1] : 0; }
        public static bool Active { get { return PlayerPrefs.GetInt(Prefix + "active", 0) == 1; } }
        /// Next round index 0..5; 6 = season finished.
        public static int NextRound { get { return PlayerPrefs.GetInt(Prefix + "round", 0); } }
        public static bool Finished { get { return Active && NextRound >= Calendar.Length; } }
        public static int Points(string code)
        { return PlayerPrefs.GetInt(Prefix + "pts_" + code, 0); }
        public static int Wins(string code)
        { return PlayerPrefs.GetInt(Prefix + "win_" + code, 0); }

        public static void StartSeason()
        {
            Reset();
            PlayerPrefs.SetInt(Prefix + "active", 1);
            PlayerPrefs.SetInt(Prefix + "round", 0);
            PlayerPrefs.Save();
            Debug.Log("[ApexLean] championship season started rounds=" + Calendar.Length);
        }
        public static void Reset()
        {
            foreach (string c in Codes)
            {
                PlayerPrefs.DeleteKey(Prefix + "pts_" + c);
                PlayerPrefs.DeleteKey(Prefix + "win_" + c);
            }
            PlayerPrefs.DeleteKey(Prefix + "active");
            PlayerPrefs.DeleteKey(Prefix + "round");
            PlayerPrefs.DeleteKey(Prefix + "log");
            PlayerPrefs.Save();
        }
        /// Record one finished round from ordered result codes (P1 first).
        /// Returns player points gained. Advances the calendar.
        public static int RecordRound(IList<string> orderedCodes)
        {
            int gained = 0;
            for (int i = 0; i < orderedCodes.Count; i++)
            {
                string code = orderedCodes[i] == "YOU" ? "YOU" : orderedCodes[i];
                int pts = PointsFor(i + 1);
                PlayerPrefs.SetInt(Prefix + "pts_" + code, Points(code) + pts);
                if (i == 0) PlayerPrefs.SetInt(Prefix + "win_" + code, Wins(code) + 1);
                if (code == "YOU") gained = pts;
            }
            int round = NextRound;
            var log = RoundLog();
            log.Add("R" + (round + 1) + " " + Calendar[Mathf.Clamp(round, 0, Calendar.Length - 1)].Name
                + " P" + (orderedCodes.IndexOf("YOU") + 1) + " +" + gained + "pts");
            PlayerPrefs.SetString(Prefix + "log", string.Join(";", log.ToArray()));
            PlayerPrefs.SetInt(Prefix + "round", round + 1);
            PlayerPrefs.Save();
            Debug.Log("[ApexLean] championship round " + (round + 1) + " recorded playerPts+"
                + gained + " total=" + Points("YOU") + " next=" + NextRound);
            return gained;
        }
        public static List<string> RoundLog()
        {
            string s = PlayerPrefs.GetString(Prefix + "log", "");
            var list = new List<string>();
            if (!string.IsNullOrEmpty(s)) list.AddRange(s.Split(';'));
            return list;
        }
        public struct Standing { public string Code, Name; public int Points, Wins; public bool IsPlayer; }
        public static List<Standing> Standings()
        {
            var names = new Dictionary<string, string>();
            foreach (var r in RivalAI.CreateGrid()) names[r.Code] = r.Name;
            var rows = new List<Standing>();
            foreach (string c in Codes)
                rows.Add(new Standing
                {
                    Code = c,
                    Name = c == "YOU" ? "King Yarrr " + GarageConfig.Number : names[c],
                    Points = Points(c), Wins = Wins(c), IsPlayer = c == "YOU"
                });
            rows.Sort((a, b) => b.Points != a.Points
                ? b.Points.CompareTo(a.Points) : b.Wins.CompareTo(a.Wins));
            return rows;
        }
        public static Standing Champion { get { return Standings()[0]; } }
    }

    /// Qualifying: solo 3 laps, best lap vs deterministic AI benchmark
    /// times (track/difficulty/weather scaled) -> grid slot 1..11 for
    /// the next race on the same track. Persisted until consumed.
    public static class QualiStore
    {
        // AI quali best-lap benchmarks at PRO/cerah (s), fastest first,
        // tuned just under measured AI race best laps (Stage B/C).
        static readonly float[,] Bench =
        {
            { 103.2f, 104.0f, 104.6f, 105.3f, 106.1f, 106.8f, 107.6f, 108.5f, 109.6f, 110.8f },
            { 81.6f, 82.3f, 82.9f, 83.6f, 84.4f, 85.2f, 86.1f, 87.1f, 88.3f, 89.6f },
            { 91.2f, 92.0f, 92.7f, 93.5f, 94.4f, 95.3f, 96.3f, 97.4f, 98.7f, 100.1f },
        };
        public static float BenchTime(int track, int i)
        {
            float t = Bench[Mathf.Clamp(track, 0, 2), Mathf.Clamp(i, 0, 9)];
            t /= Difficulty.Pace[Difficulty.Idx];       // LEGEND faster
            t /= (0.55f + 0.45f * EnvConfig.Grip);      // rain slows everyone
            return t;
        }
        public static int GridSlotFor(float bestLap, int track)
        {
            if (bestLap <= 0f) return 11;
            int slot = 1;
            for (int i = 0; i < 10; i++) if (bestLap > BenchTime(track, i)) slot++;
            return Mathf.Clamp(slot, 1, 11);
        }
        public static void Save(int slot, int track, float bestLap)
        {
            PlayerPrefs.SetInt("quali_slot", slot);
            PlayerPrefs.SetInt("quali_track", track);
            PlayerPrefs.SetFloat("quali_best", bestLap);
            PlayerPrefs.Save();
            Debug.Log("[ApexLean] qualifying slot=P" + slot + " track="
                + ProgressStore.TrackNames[track] + " best=" + bestLap.ToString("0.000"));
        }
        /// Slot for a race on this track, or 9 (default) if none/other track.
        public static int SlotFor(int track)
        {
            if (PlayerPrefs.GetInt("quali_track", -1) != track) return 9;
            return Mathf.Clamp(PlayerPrefs.GetInt("quali_slot", 9), 1, 11);
        }
        public static bool HasFor(int track)
        { return PlayerPrefs.GetInt("quali_track", -1) == track; }
        public static void Consume() { PlayerPrefs.DeleteKey("quali_track"); PlayerPrefs.Save(); }
    }

    /// Full replay: 10 Hz transforms of player + 10 rivals for the last
    /// race (5 laps ~550 s -> ~5500 frames, <1 MB). Playback interpolates.
    /// TT ghost: best-lap player samples keyed by in-lap distance,
    /// session-only (honest: not persisted across reloads).
    public static class ReplayStore
    {
        public struct Frame
        {
            public float T, PX, PY, PZ, PHeading, PLean, PSpeed, PDist;
            public float[] RDist, RLat, RSpeed; // 10 rivals (dist/lat on track)
        }
        public static readonly List<Frame> Frames = new List<Frame>();
        public static int TrackId;
        public static float Duration { get { return Frames.Count > 0 ? Frames[Frames.Count - 1].T : 0f; } }
        public static bool Has { get { return Frames.Count > 20; } }
        static readonly System.Collections.Generic.Stack<float[]> _pool =
            new System.Collections.Generic.Stack<float[]>();
        public static int PoolCount { get { return _pool.Count; } }
        public static void Clear()
        {
            // Stage E pooling: recycle rival arrays instead of GC churn
            foreach (var f in Frames)
            {
                if (f.RDist != null) _pool.Push(f.RDist);
                if (f.RLat != null) _pool.Push(f.RLat);
                if (f.RSpeed != null) _pool.Push(f.RSpeed);
            }
            Frames.Clear();
        }
        static float[] Rent() { return _pool.Count > 0 ? _pool.Pop() : new float[10]; }
        public static void Record(float t, MotorcyclePhysics p, RivalAI[] rivals, int active, float playerDist = 0f)
        {
            var f = new Frame
            {
                T = t, PX = p.X, PY = p.Y, PZ = p.Z,
                PHeading = p.Heading, PLean = p.Lean, PSpeed = p.SpeedKmh, PDist = playerDist,
                RDist = Rent(), RLat = Rent(), RSpeed = Rent()
            };
            for (int i = 0; i < 10; i++)
            {
                if (i < active && i < rivals.Length)
                { f.RDist[i] = rivals[i].Dist; f.RLat[i] = rivals[i].Lat; f.RSpeed[i] = rivals[i].SpeedKmh; }
                else { f.RDist[i] = -9999f; }
            }
            Frames.Add(f);
        }
        static int Find(float t)
        {
            int lo = 0, hi = Frames.Count - 1;
            if (t <= 0f) return 0;
            if (t >= Duration) return hi;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (Frames[mid].T < t) lo = mid + 1; else hi = mid;
            }
            return Mathf.Max(0, lo - 1);
        }
        static float LerpAngle(float a, float b, float f)
        {
            float d = Mathf.DeltaAngle(a * Mathf.Rad2Deg, b * Mathf.Rad2Deg) * Mathf.Deg2Rad;
            return a + d * f;
        }
        /// Interpolated sample; rival arrays written into caller buffers.
        public static void Sample(float t, out Vector3 pos, out float heading,
            out float lean, out float speed, float[] rDist, float[] rLat, float[] rSpeed)
        {
            float pd; Sample(t, out pos, out heading, out lean, out speed, out pd, rDist, rLat, rSpeed);
        }
        public static void Sample(float t, out Vector3 pos, out float heading,
            out float lean, out float speed, out float pDist,
            float[] rDist, float[] rLat, float[] rSpeed)
        {
            pos = Vector3.zero; heading = 0f; lean = 0f; speed = 0f; pDist = 0f;
            if (Frames.Count == 0) return;
            int i = Find(t);
            Frame a = Frames[i];
            Frame b = Frames[Mathf.Min(i + 1, Frames.Count - 1)];
            float span = Mathf.Max(b.T - a.T, 0.0001f);
            float f = Mathf.Clamp01((t - a.T) / span);
            pos = new Vector3(Mathf.Lerp(a.PX, b.PX, f), Mathf.Lerp(a.PY, b.PY, f),
                              Mathf.Lerp(a.PZ, b.PZ, f));
            heading = LerpAngle(a.PHeading, b.PHeading, f);
            lean = Mathf.Lerp(a.PLean, b.PLean, f);
            speed = Mathf.Lerp(a.PSpeed, b.PSpeed, f);
            pDist = Mathf.Lerp(a.PDist, b.PDist, f);
            for (int k = 0; k < 10; k++)
            {
                rDist[k] = Mathf.Lerp(a.RDist[k], b.RDist[k], f);
                rLat[k] = Mathf.Lerp(a.RLat[k], b.RLat[k], f);
                rSpeed[k] = Mathf.Lerp(a.RSpeed[k], b.RSpeed[k], f);
            }
        }

        // ---- TT ghost (best lap, session memory) ----
        public struct GhostSample { public float Dist, X, Y, Z, Heading, Lean; }
        static readonly List<GhostSample>[] _ghost = { new List<GhostSample>(), new List<GhostSample>(), new List<GhostSample>() };
        static readonly float[] _ghostLap = { -1f, -1f, -1f };
        public static bool HasGhost(int track) { return _ghost[Mathf.Clamp(track, 0, 2)].Count > 20; }
        public static float GhostLap(int track) { return _ghostLap[Mathf.Clamp(track, 0, 2)]; }
        public static void SaveGhost(int track, List<GhostSample> samples, float lapTime)
        {
            int t = Mathf.Clamp(track, 0, 2);
            _ghost[t].Clear(); _ghost[t].AddRange(samples); _ghostLap[t] = lapTime;
            Debug.Log("[ApexLean] TT ghost saved track=" + ProgressStore.TrackNames[t]
                + " lap=" + lapTime.ToString("0.000") + " samples=" + samples.Count);
        }
        public static bool GhostAt(int track, float distInLap, out Vector3 pos,
            out float heading, out float lean)
        {
            pos = Vector3.zero; heading = 0f; lean = 0f;
            var g = _ghost[Mathf.Clamp(track, 0, 2)];
            if (g.Count < 2) return false;
            if (distInLap <= g[0].Dist) { pos = new Vector3(g[0].X, g[0].Y, g[0].Z); heading = g[0].Heading; lean = g[0].Lean; return true; }
            int lo = 0, hi = g.Count - 1;
            while (lo < hi) { int mid = (lo + hi) / 2; if (g[mid].Dist < distInLap) lo = mid + 1; else hi = mid; }
            int i = Mathf.Max(0, lo - 1);
            var a = g[i]; var b = g[Mathf.Min(i + 1, g.Count - 1)];
            float f = Mathf.Clamp01((distInLap - a.Dist) / Mathf.Max(b.Dist - a.Dist, 0.001f));
            pos = new Vector3(Mathf.Lerp(a.X, b.X, f), Mathf.Lerp(a.Y, b.Y, f), Mathf.Lerp(a.Z, b.Z, f));
            heading = LerpAngle(a.Heading, b.Heading, f);
            lean = Mathf.Lerp(a.Lean, b.Lean, f);
            return true;
        }
    }
}
