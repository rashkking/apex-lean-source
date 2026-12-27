using System.Collections.Generic;
using UnityEngine;
using ApexLean.Core;
namespace ApexLean.Gameplay
{
    /// Stage C: garage config (livery/suit/helmet/number, persisted),
    /// progress store (best laps per track/mode, wins/podiums,
    /// championship points, results history, local leaderboard with
    /// original AI benchmark names), and the second original circuit
    /// "Pantai Senja" (coastal, procedural Catmull-Rom centerline,
    /// no real-circuit branding/assets).
    public static class GarageConfig
    {
        public static readonly string[] LiveryNames =
            { "MERAH", "BIRU", "HIJAU", "KUNING", "UNGU", "ORANYE", "TEAL", "HITAM" };
        public static readonly Color[] LiveryColors =
        {
            new Color(0.88f, 0.08f, 0.10f), new Color(0.08f, 0.32f, 0.90f),
            new Color(0.10f, 0.68f, 0.26f), new Color(0.98f, 0.78f, 0.08f),
            new Color(0.52f, 0.20f, 0.85f), new Color(0.98f, 0.48f, 0.08f),
            new Color(0.05f, 0.68f, 0.68f), new Color(0.10f, 0.10f, 0.13f),
        };
        public static readonly string[] SuitNames =
            { "MERAH", "BIRU", "HITAM", "HIJAU", "PINK", "PUTIH" };
        public static readonly Color[] SuitColors =
        {
            new Color(0.88f, 0.08f, 0.10f), new Color(0.08f, 0.32f, 0.90f),
            new Color(0.12f, 0.13f, 0.17f), new Color(0.10f, 0.65f, 0.26f),
            new Color(0.95f, 0.35f, 0.65f), new Color(0.95f, 0.96f, 0.98f),
        };
        public static readonly string[] HelmetNames =
            { "PUTIH", "MERAH", "BIRU", "KUNING", "HITAM", "TEAL" };
        public static readonly Color[] HelmetColors =
        {
            new Color(0.96f, 0.97f, 0.98f), new Color(0.88f, 0.08f, 0.10f),
            new Color(0.08f, 0.32f, 0.90f), new Color(0.98f, 0.78f, 0.08f),
            new Color(0.10f, 0.10f, 0.13f), new Color(0.05f, 0.68f, 0.68f),
        };
        public static readonly int[] Numbers = { 27, 7, 11, 23, 99, 5 };
        public static int Livery, Suit, Helmet, NumberIdx;
        public static int Version; // bumped on change; bootstrap repaints
        public static int Number { get { return Numbers[Mathf.Clamp(NumberIdx, 0, Numbers.Length - 1)]; } }
        public static Color LiveryColor { get { return LiveryColors[Mathf.Clamp(Livery, 0, LiveryColors.Length - 1)]; } }
        public static Color SuitColor { get { return SuitColors[Mathf.Clamp(Suit, 0, SuitColors.Length - 1)]; } }
        public static Color HelmetColor { get { return HelmetColors[Mathf.Clamp(Helmet, 0, HelmetColors.Length - 1)]; } }
        static bool _loaded;
        public static void Load()
        {
            if (_loaded) return; _loaded = true;
            Livery = Mathf.Clamp(PlayerPrefs.GetInt("garage_livery", 0), 0, LiveryColors.Length - 1);
            Suit = Mathf.Clamp(PlayerPrefs.GetInt("garage_suit", 0), 0, SuitColors.Length - 1);
            Helmet = Mathf.Clamp(PlayerPrefs.GetInt("garage_helmet", 0), 0, HelmetColors.Length - 1);
            NumberIdx = Mathf.Clamp(PlayerPrefs.GetInt("garage_number", 0), 0, Numbers.Length - 1);
        }
        public static void Reload() { _loaded = false; Load(); }
        public static void Save()
        {
            PlayerPrefs.SetInt("garage_livery", Livery);
            PlayerPrefs.SetInt("garage_suit", Suit);
            PlayerPrefs.SetInt("garage_helmet", Helmet);
            PlayerPrefs.SetInt("garage_number", NumberIdx);
            PlayerPrefs.Save(); Version++;
            Debug.Log("[ApexLean] garage livery=" + LiveryNames[Livery]
                + " suit=" + SuitNames[Suit] + " helmet=" + HelmetNames[Helmet]
                + " number=" + Number);
        }
    }

    public static class ProgressStore
    {
        public static string Prefix = "prog_"; // tests override + clear
        public static readonly string[] TrackNames = { "JEREZ", "PANTAI SENJA", "KABUT PUNCAK" };
        public static readonly string[] ModeNames = { "QUICK", "RACE", "TT", "PRACTICE", "SPRINT" };
        static readonly int[] PointsTable = { 25, 20, 16, 13, 11, 10, 9, 8, 7, 6, 5 };
        // Original fictional benchmark riders (not real people/teams).
        static readonly string[] BenchNames =
            { "Raka Pradana", "Dimas Aryo", "Sinta Laras", "Bimo Aditama",
              "Nara Wijaya", "Galih Prasetyo", "Tania Kirana", "Fajar Nugroho" };
        // benchmark best laps per track (s), tuned near AI pace Stage B
        static readonly float[,] BenchTimes =
            { { 103.8f, 105.1f, 106.4f, 107.9f, 109.3f, 111.0f, 112.8f, 115.2f },
              { 83.0f, 84.2f, 85.5f, 86.9f, 88.4f, 90.0f, 91.8f, 93.8f },
              { 92.4f, 93.7f, 95.0f, 96.5f, 98.0f, 99.7f, 101.5f, 103.7f } };

        public static float BestLap(int track, int mode)
        { return PlayerPrefs.GetFloat(Prefix + "best_" + track + "_" + mode, -1f); }
        public static int Races { get { return PlayerPrefs.GetInt(Prefix + "races", 0); } }
        public static int Wins { get { return PlayerPrefs.GetInt(Prefix + "wins", 0); } }
        public static int Podiums { get { return PlayerPrefs.GetInt(Prefix + "podiums", 0); } }
        public static int ChampPoints { get { return PlayerPrefs.GetInt(Prefix + "points", 0); } }

        /// Returns true if new personal best for track/mode.
        public static bool RecordLap(int track, int mode, float lapTime)
        {
            if (lapTime < 20f || track < 0 || track > 2 || mode < 0 || mode > 4) return false;
            float cur = BestLap(track, mode);
            if (cur > 0f && lapTime >= cur) return false;
            PlayerPrefs.SetFloat(Prefix + "best_" + track + "_" + mode, lapTime);
            PlayerPrefs.Save();
            Debug.Log("[ApexLean] PB track=" + TrackNames[track] + " mode=" + ModeNames[mode]
                + " lap=" + lapTime.ToString("0.000"));
            return true;
        }

        public static void RecordRace(int track, int mode, int pos, float bestLap)
        {
            PlayerPrefs.SetInt(Prefix + "races", Races + 1);
            if (mode != 2 && mode != 3) // race modes only: wins/podiums/points
            {
                if (pos == 1) PlayerPrefs.SetInt(Prefix + "wins", Wins + 1);
                if (pos <= 3) PlayerPrefs.SetInt(Prefix + "podiums", Podiums + 1);
                int pts = mode == 4 ? SprintConfig.PointsFor(pos) // Stage F sprint table
                    : pos >= 1 && pos <= PointsTable.Length ? PointsTable[pos - 1] : 0;
                PlayerPrefs.SetInt(Prefix + "points", ChampPoints + pts);
            }
            var hist = History();
            hist.Insert(0, TrackNames[Mathf.Clamp(track, 0, 2)] + "|" + ModeNames[Mathf.Clamp(mode, 0, 4)]
                + "|P" + pos + "|" + (bestLap > 0f ? bestLap.ToString("0.000",
                    System.Globalization.CultureInfo.InvariantCulture) : "-"));
            if (hist.Count > 12) hist.RemoveRange(12, hist.Count - 12);
            PlayerPrefs.SetString(Prefix + "history", string.Join(";", hist.ToArray()));
            PlayerPrefs.Save();
            Debug.Log("[ApexLean] progress races=" + Races + " wins=" + Wins
                + " podiums=" + Podiums + " points=" + ChampPoints);
        }
        public static List<string> History()
        {
            string s = PlayerPrefs.GetString(Prefix + "history", "");
            var list = new List<string>();
            if (!string.IsNullOrEmpty(s)) list.AddRange(s.Split(';'));
            return list;
        }
        public struct BoardRow { public string Name; public float Time; public bool IsPlayer; }
        /// Local leaderboard: player best (any mode) merged with AI
        /// benchmark names, sorted. Player row only if a best exists.
        public static List<BoardRow> Leaderboard(int track)
        {
            var rows = new List<BoardRow>();
            float pb = -1f;
            for (int m = 0; m < 5; m++)
            {
                float b = BestLap(track, m);
                if (b > 0f && (pb < 0f || b < pb)) pb = b;
            }
            if (pb > 0f) rows.Add(new BoardRow { Name = "YOU " + GarageConfig.Number, Time = pb, IsPlayer = true });
            for (int i = 0; i < BenchNames.Length; i++)
                rows.Add(new BoardRow { Name = BenchNames[i], Time = BenchTimes[Mathf.Clamp(track, 0, 2), i], IsPlayer = false });
            rows.Sort((a, b) => a.Time.CompareTo(b.Time));
            return rows;
        }
        public static void ClearAll()
        {
            for (int t = 0; t < 3; t++) for (int m = 0; m < 5; m++)
                PlayerPrefs.DeleteKey(Prefix + "best_" + t + "_" + m);
            foreach (string k in new[] { "races", "wins", "podiums", "points", "history" })
                PlayerPrefs.DeleteKey(Prefix + k);
            PlayerPrefs.Save();
        }
    }

    /// Original coastal circuit: closed Catmull-Rom through hand-placed
    /// control points, arc-length resampled at 8 m (same Step contract
    /// as Jerez centerline), gentle periodic elevation. Validated:
    /// lap ~4.15 km, tightest corner ~98 km/h, sections >250 m apart
    /// (no nearest-hint confusion), start straight heading +X.
    public static class CoastalTrack
    {
        public static TrackCenterline Build()
        {
            float[,] cp = {
                {0,0},{220,10},{430,40},{600,130},{660,300},{600,470},
                {430,540},{470,700},{620,820},{580,990},{380,1080},
                {150,1030},{40,900},{120,760},{-40,640},{-160,480},
                {-120,300},{-220,140},{-140,20} };
            int n = cp.GetLength(0);
            var dense = new List<Vector2>();
            for (int i = 0; i < n; i++)
            {
                Vector2 p0 = P(cp, i - 1, n), p1 = P(cp, i, n),
                        p2 = P(cp, i + 1, n), p3 = P(cp, i + 2, n);
                for (int k = 0; k < 200; k++)
                {
                    float t = k / 200f, t2 = t * t, t3 = t2 * t;
                    dense.Add(0.5f * ((2f * p1) + (-p0 + p2) * t
                        + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2
                        + (-p0 + 3f * p1 - 3f * p2 + p3) * t3) * 1.15f);
                }
            }
            var cum = new float[dense.Count + 1];
            for (int i = 1; i <= dense.Count; i++)
                cum[i] = cum[i - 1] + Vector2.Distance(dense[i - 1], dense[i % dense.Count]);
            float lap = cum[dense.Count];
            var track = new TrackCenterline { Step = 8f };
            int j = 0;
            for (float s = 0f; s + 8f <= lap; s += 8f)
            {
                while (j + 1 < cum.Length && cum[j + 1] < s) j++;
                float seg = Mathf.Max(cum[j + 1] - cum[j], 0.001f);
                float t = (s - cum[j]) / seg;
                Vector2 a = dense[j % dense.Count], b = dense[(j + 1) % dense.Count];
                Vector2 q = Vector2.Lerp(a, b, t);
                float y = 5f + 3.5f * Mathf.Sin(s / lap * Mathf.PI * 4f + 0.7f)
                              + 1.5f * Mathf.Sin(s / lap * Mathf.PI * 10f);
                track.Points.Add(new[] { q.x, y, q.y });
            }
            Debug.Log("[ApexLean] coastal track points=" + track.Points.Count
                + " lap=" + track.LapLength.ToString("0") + "m");
            return track;
        }
        static Vector2 P(float[,] cp, int i, int n)
        {
            int k = ((i % n) + n) % n;
            return new Vector2(cp[k, 0], cp[k, 1]);
        }
    }
}
