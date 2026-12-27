using System;
using System.Collections.Generic;
namespace ApexLean.Core
{
    /// Ten rival characters (Stage B grid = 10 AI + player): curvature
    /// braking points, apex line, overtake, defense, avoidance, bounded
    /// realistic mistakes, per-rider launch reaction, subtle rubber-band
    /// (+-1.5% max, set by RaceManager). Speed varies per corner.
    public sealed class RivalAI
    {
        public string Name, Code;
        public float Skill, BrakeLate, Apex, Overtake, Defend, Mistake;
        public float Dist, Lat, SpeedKmh, OffTrackTime;
        public float Wobble; // seconds of post-contact instability (visual + speed)
        public float StartDist, FinishDist, FinishTime = -1f, BestLap = -1f;
        public float LaunchDelay, Rubber = 1f; // reaction time + subtle catch-up
        public bool Finished;
        public float Progress { get { return Dist - StartDist; } }
        // PhysVis2 observable behaviour state (HUD/debug + self-test):
        public string Mode = "race"; // race|overtake|defend|avoid|mistake|wobble
        public int Overtakes, Defends, Mistakes, Avoids;
        public bool Braking, Slipstream;
        public float Lean, LeanVel, Throttle, Brake, AccelKmh; // physical AI states
        public float RacingLineLat;
        float _mistakeT, _mistakeLat, _commitT, _commitLat, _otCool, _defCool, _avCool;
        static readonly Random Rng = new Random(27);

        public static RivalAI[] CreateGrid()
        {
            string[] codes = { "BLU", "YEL", "GRN", "PUR", "TEA",
                               "ORG", "PNK", "WHT", "BLK", "LIM" };
            var defs = new[]
            {
                new RivalAI { Name="Aggressive",  Skill=0.962f, BrakeLate=0.82f, Apex=1.15f, Overtake=1.0f, Defend=0.3f, Mistake=0.010f, LaunchDelay=0.05f },
                new RivalAI { Name="Defensive",   Skill=0.945f, BrakeLate=1.00f, Apex=0.95f, Overtake=0.4f, Defend=1.0f, Mistake=0.005f, LaunchDelay=0.18f },
                new RivalAI { Name="Balanced",    Skill=0.954f, BrakeLate=0.95f, Apex=1.00f, Overtake=0.7f, Defend=0.6f, Mistake=0.006f, LaunchDelay=0.10f },
                new RivalAI { Name="LateBraking", Skill=0.950f, BrakeLate=0.74f, Apex=0.90f, Overtake=0.8f, Defend=0.4f, Mistake=0.012f, LaunchDelay=0.22f },
                new RivalAI { Name="Consistent",  Skill=0.940f, BrakeLate=1.05f, Apex=1.00f, Overtake=0.5f, Defend=0.5f, Mistake=0.002f, LaunchDelay=0.08f },
                new RivalAI { Name="Charger",     Skill=0.948f, BrakeLate=0.86f, Apex=1.08f, Overtake=0.9f, Defend=0.35f, Mistake=0.011f, LaunchDelay=0.03f },
                new RivalAI { Name="Smooth",      Skill=0.952f, BrakeLate=0.98f, Apex=1.05f, Overtake=0.55f, Defend=0.65f, Mistake=0.004f, LaunchDelay=0.15f },
                new RivalAI { Name="Blocker",     Skill=0.936f, BrakeLate=1.02f, Apex=0.92f, Overtake=0.35f, Defend=1.0f, Mistake=0.006f, LaunchDelay=0.25f },
                new RivalAI { Name="Rookie",      Skill=0.928f, BrakeLate=1.08f, Apex=0.88f, Overtake=0.45f, Defend=0.25f, Mistake=0.016f, LaunchDelay=0.35f },
                new RivalAI { Name="Veteran",     Skill=0.958f, BrakeLate=0.92f, Apex=1.02f, Overtake=0.75f, Defend=0.8f, Mistake=0.003f, LaunchDelay=0.12f },
            };
            // Start grid: 2 per row, player in row 5 left (dist 0, lat -2.4).
            float[] gridDist = { 36f, 36f, 27f, 27f, 18f, 18f, 9f, 9f, 0f, -9f };
            float[] gridLat  = { -2.4f, 2.4f, -2.4f, 2.4f, -2.4f, 2.4f, -2.4f, 2.4f, 2.4f, -2.4f };
            for (int i = 0; i < defs.Length; i++)
            {
                defs[i].Code = codes[i];
                defs[i].Dist = defs[i].StartDist = gridDist[i];
                defs[i].Lat = gridLat[i];
                defs[i].SpeedKmh = 0f;
            }
            return defs;
        }

        public struct Traffic { public float Dist, Lat, SpeedKmh; }

        public void Step(float dt, TrackCenterline track, IList<Traffic> others)
        {
            if (LaunchDelay > 0f) { LaunchDelay -= dt; Mode = "launch"; return; }
            float target = 276f;
            float vNow = SpeedKmh / 3.6f;
            float scan = Math.Max(70f, vNow * vNow / (2f * 14f) + 40f); // braking zone scan
            foreach (float frac in new[] { 0.15f, 0.35f, 0.6f, 1.0f })
            {
                float look = scan * frac;
                float curv = Math.Abs(track.CurvatureAt(Dist + look));
                if (curv < 0.0008f) continue;
                // corner speed at 50 deg lean grip limit, skill-scaled
                float cornerV = (float)Math.Sqrt(9.81 * Math.Tan(0.87) * (0.86f + Skill * 0.14f) / curv) * 3.6f;
                float brakeDist = Math.Max(look * BrakeLate, 8f);
                float cv = cornerV / 3.6f;
                float reachable = (float)Math.Sqrt(Math.Max(cv * cv + 2f * 14.5f * brakeDist, 0f)) * 3.6f;
                target = Math.Min(target, Math.Max(cornerV, reachable));
            }
            // Pace balance vs achievable player-physics lap times (RaceSim:
            // AI best 90.5s vs autopilot 114.7s unscaled): rivals are
            // ~15% slower through corners but keep near-full straight
            // speed, so the player fights them in braking zones, not by
            // zooming past on straights.
            float pace = Skill * (0.74f + 0.15f * Clamp(target / 276f, 0f, 1f));
            target *= pace * Rubber; // rubber-band capped +-1.5%
            if (Finished) target = Math.Min(target, 150f); // cool-down lap pace
            // Racing line phases: outside on entry (curv far), apex
            // inside (curv near), drift out on exit (curv behind).
            float cFar = track.CurvatureAt(Dist + 95f);
            float cMid = track.CurvatureAt(Dist + 38f);
            float cNear = track.CurvatureAt(Dist + 6f);
            float lineCurv = 0.45f * cMid + 0.35f * cNear + 0.20f * cFar;
            float wantLat = Clamp(-lineCurv * 320f * Apex, -3.9f, 3.9f);
            RacingLineLat = wantLat;
            string mode = "race"; Slipstream = false;
            _commitT -= dt; _otCool -= dt; _defCool -= dt; _avCool -= dt;
            foreach (Traffic o in others)
            {
                float gap = o.Dist - Dist;
                if (gap == 0f && o.Lat == Lat && o.SpeedKmh == SpeedKmh) continue; // self in traffic list
                if (gap > 0f && gap < 26f)
                {
                    if (gap > 4f && gap < 22f && Math.Abs(o.Lat - Lat) < 1.6f
                        && Math.Abs(track.CurvatureAt(Dist + 60f)) < 0.0012f)
                    { Slipstream = true; target += 7f; } // tow on the straight
                    if (SpeedKmh > o.SpeedKmh + 4f && Overtake > 0.45f && gap < 20f)
                    {
                        if (_commitT <= 0f)
                        {
                            _commitLat = Clamp(o.Lat + (o.Lat > 0f ? -3.1f : 3.1f), -4.4f, 4.4f);
                            _commitT = 2.2f; // commitment window: no flip-flop
                            if (_otCool <= 0f) { Overtakes++; _otCool = 4f; }
                        }
                        wantLat = _commitLat; mode = "overtake";
                    }
                    else if (gap < 11f) target = Math.Min(target, o.SpeedKmh + gap * 1.2f);
                }
                if (gap < 0f && gap > -16f && Defend > 0.55f && Math.Abs(track.CurvatureAt(Dist + 45f)) > 0.002f)
                {
                    wantLat = Clamp(-Math.Sign(track.CurvatureAt(Dist + 45f)) * 2.6f, -3.4f, 3.4f);
                    mode = "defend";
                    if (_defCool <= 0f) { Defends++; _defCool = 5f; }
                }
                if (Math.Abs(gap) < 6f && Math.Abs(o.Lat - Lat) < 1.5f)
                    wantLat = Clamp(Lat + (Lat >= o.Lat ? 1.8f : -1.8f), -4.2f, 4.2f);
                // close-quarters avoidance: lift + move away before contact
                bool closing = gap > 0f && SpeedKmh > o.SpeedKmh + 8f;
                if ((Math.Abs(gap) < 5.5f || closing && gap < 9f) && Math.Abs(o.Lat - Lat) < 1.9f)
                {
                    wantLat = Clamp(o.Lat + (Lat >= o.Lat ? 2.4f : -2.4f), -4.2f, 4.2f);
                    if (gap > 0f) target = Math.Min(target, o.SpeedKmh + 10f);
                    if (mode == "race") { mode = "avoid"; if (_avCool <= 0f) { Avoids++; _avCool = 3f; } }
                }
            }
            if (Wobble > 0f) { Wobble -= dt; target *= 0.82f; mode = "wobble"; }
            _mistakeT -= dt;
            if (_mistakeT <= 0f)
            {
                _mistakeT = 6f + (float)Rng.NextDouble() * 14f;
                if (Rng.NextDouble() < Mistake * 22f) { _mistakeLat = ((float)Rng.NextDouble() - 0.5f) * 3.4f; target *= 0.94f; Mistakes++; mode = "mistake"; }
                else _mistakeLat = 0f;
            }
            wantLat = Clamp(wantLat + _mistakeLat * 0.4f, -4.8f, 4.8f);
            // Human-like drive: rivals accelerate like the player bike,
            // not a constant 20 km/h/s rocket (playtest gap -298 m).
            Braking = target < SpeedKmh - 6f;
            Mode = mode;
            // Smooth pedals: throttle/brake ramp like a rider's hand,
            // longitudinal jerk limited, accel tapers with speed/gear.
            float thrT = target > SpeedKmh + 2f ? Clamp((target - SpeedKmh) / 45f, 0.25f, 1f) : 0f;
            float brkT = target < SpeedKmh - 4f ? Clamp((SpeedKmh - target) / 70f, 0.2f, 1f) : 0f;
            // trail-braking: light brake held into turn-in, released to apex
            if (Math.Abs(cNear) > 0.004f && SpeedKmh > 60f) brkT = Math.Max(brkT, 0.18f);
            Throttle += (thrT - Throttle) * Math.Min(1f, dt * (thrT > Throttle ? 3.2f : 6f));
            Brake += (brkT - Brake) * Math.Min(1f, dt * (brkT > Brake ? 5f : 4f));
            float accelCap = (26f - 15f * Clamp(SpeedKmh / 240f, 0f, 1f)) * Throttle;
            float decel = -58f * Brake / BrakeLate - (Throttle < 0.05f ? 5f : 0f); // engine brake
            float accelWant = Clamp(target - SpeedKmh, decel, Math.Max(accelCap, 0.5f));
            if (target <= SpeedKmh && Brake < 0.05f) accelWant = Math.Min(accelWant, 0f);
            AccelKmh += Clamp(accelWant - AccelKmh, -150f * dt, 150f * dt); // jerk
            SpeedKmh = Math.Max(0f, SpeedKmh + AccelKmh * dt);
            Dist += SpeedKmh / 3.6f * dt;
            // lateral move rate limited by speed (no rail teleport)
            float latRate = 1.1f + SpeedKmh / 90f;
            Lat += Clamp(wantLat - Lat, -latRate * dt, latRate * dt);
            // Lean progression: spring-damper toward physical lean,
            // cap 42 deg, builds/releases progressively (anti-rebah).
            float v = SpeedKmh / 3.6f;
            float leanCurv = 0.65f * track.CurvatureAt(Dist + 4f)
                           + 0.35f * track.CurvatureAt(Dist + 18f);
            float leanTarget = Clamp((float)Math.Atan(v * v * leanCurv / 9.81f) * 0.84f,
                -0.733f, 0.733f) * Clamp((SpeedKmh - 25f) / 55f, 0f, 1f);
            LeanVel += ((leanTarget - Lean) * 15f - LeanVel * 7.1f) * dt; // zeta~0.92, progressive
            Lean = Clamp(Lean + LeanVel * dt, -0.78f, 0.78f);
            if (Math.Abs(Lat) > 6.2f) OffTrackTime += dt;
        }
        static float Clamp(float v, float a, float b) { return Math.Max(a, Math.Min(b, v)); }
    }
}
