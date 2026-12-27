using System.Collections.Generic;
using UnityEngine;
using ApexLean.Core;
namespace ApexLean.Gameplay
{
    /// Stage F: third original circuit "Kabut Puncak" (mountain/mist,
    /// procedural Catmull-Rom centerline, no real-circuit branding),
    /// Sprint mode points table, and smoothed rival visual lean.
    /// Geometry validated offline before coding: lap ~4.52 km,
    /// tightest corner R~70 m (~95 km/h), nearest non-adjacent
    /// section ~247 m apart (no nearest-hint confusion), start
    /// straight heading +X like the other tracks.
    public static class MountainTrack
    {
        public static TrackCenterline Build()
        {
            float[,] cp = {
                {0,0},{240,-30},{500,-10},{720,90},{800,280},{660,430},
                {470,470},{520,660},{720,760},{730,980},{540,1120},
                {320,1030},{280,830},{70,730},{-140,840},{-310,670},
                {-230,460},{-420,300},{-320,100},{-140,10} };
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
                        + (-p0 + 3f * p1 - 3f * p2 + p3) * t3));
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
                // mountain elevation: bigger swing than Pantai Senja,
                // max grade ~9% so banks/scenery stay believable
                float y = 20f + 13f * Mathf.Sin(s / lap * Mathf.PI * 6f + 0.4f)
                              + 4f * Mathf.Sin(s / lap * Mathf.PI * 14f);
                track.Points.Add(new[] { q.x, y, q.y });
            }
            Debug.Log("[ApexLean] mountain track points=" + track.Points.Count
                + " lap=" + track.LapLength.ToString("0") + "m");
            return track;
        }
        static Vector2 P(float[,] cp, int i, int n)
        {
            int k = ((i % n) + n) % n;
            return new Vector2(cp[k, 0], cp[k, 1]);
        }
    }

    /// Sprint: 3-lap short race, grid from qualifying if set else
    /// drawn P3..P9, half-ish points (MotoGP-style sprint table).
    public static class SprintConfig
    {
        public const int Laps = 3;
        static readonly int[] PointsTable = { 12, 9, 7, 6, 5, 4, 3, 2, 1, 0, 0 };
        public static int PointsFor(int pos1)
        { return pos1 >= 1 && pos1 <= PointsTable.Length ? PointsTable[pos1 - 1] : 0; }
        /// Grid slot: qualifying slot wins; otherwise a drawn slot.
        public static int DrawGridSlot(int trackId)
        {
            if (QualiStore.HasFor(trackId)) return QualiStore.SlotFor(trackId);
            return Random.Range(3, 10); // P3..P9
        }
    }

    /// Rival visual lean (Stage F fix): the old instant curvature
    /// sample at dist+10 with a 52 deg clamp could snap sign near an
    /// apex exit, so a rival ahead-right read fallen/tangled in a
    /// frozen frame. Now: curvature averaged over two lookaheads,
    /// clamp 48 deg, and exponential smoothing toward the target so
    /// lean builds/releases like a real bike instead of snapping.
    public static class RivalLean
    {
        // Lanjut2 anti-rebah: rival lean is now a physical state in
        // RivalAI (spring-damper, cap 42 deg). This Target is only a
        // fallback/QA reference: factor 0.80 (was 1.02 = fallen look),
        // speed gate so slow rivals never flop over.
        public const float MaxLeanRad = 0.733f; // 42 deg visual cap
        public static float Target(TrackCenterline track, float dist, float speedKmh)
        {
            float v = speedKmh / 3.6f;
            float curv = 0.7f * track.CurvatureAt(dist + 2f)
                       + 0.3f * track.CurvatureAt(dist + 14f);
            float gate = Mathf.Clamp01((speedKmh - 25f) / 55f);
            return Mathf.Clamp(Mathf.Atan(v * v * curv / 9.81f) * 0.80f,
                -MaxLeanRad, MaxLeanRad) * gate;
        }
        public static float Smooth(float current, float target, float dt)
        {
            if (dt <= 0f) return current;
            float k = 1f - Mathf.Exp(-dt * 3.4f);
            return current + (target - current) * k;
        }
    }
}
