using System.Collections.Generic;
using UnityEngine;
using ApexLean.Core;
namespace ApexLean.Gameplay
{
    /// Race state machine (Stage B): menu preview grid, countdown
    /// lights, racing (120 Hz fixed-step), pause, finished/results.
    /// Modes: Quick 3 lap / Race 5 lap / Time Trial 3 lap solo /
    /// Practice free. 10 AI rivals + player. Lap+sector timing,
    /// crash slide + respawn with +3 s penalty, wrong-way and
    /// off-track detection, live positions, subtle rubber-band.
    public sealed class RaceManager : MonoBehaviour
    {
        public enum State { Menu, Countdown, Racing, Paused, Finished }
        public enum Mode { Quick, Race, TimeTrial, Practice, Sprint } // Stage F sprint
        public State RaceState = State.Menu;
        public Mode RaceMode = Mode.Quick;
        public readonly MotorcyclePhysics Player = new MotorcyclePhysics();
        public RivalAI[] Rivals = RivalAI.CreateGrid();
        public TrackCenterline Track = new TrackCenterline();
        public int TrackId;                 // 0 Jerez, 1 Pantai Senja, 2 Kabut Puncak (Stage F)
        // Stage D
        public bool Qualifying;             // solo timed laps -> grid slot
        public int ChampRound = -1;         // championship round idx or -1
        public int CustomLaps;              // 0 = mode default
        public int GridSlot = 9;            // player grid slot 1..11
        public float PlayerStartDist;       // physical grid dist of player
        public int LastQualiSlot = -1;
        float _replayAcc, _ghostAcc;
        readonly List<ReplayStore.GhostSample> _ghostLapSamples =
            new List<ReplayStore.GhostSample>();
        public bool RecordProgress = true;  // editor sims disable
        public int Lap = 1, TotalLaps = 3;
        public float LapTime, LastLap = -1f, BestLap = -1f, Countdown;
        public float RaceTime, PlayerDist, PenaltyTotal;
        public int Sector = 1;                       // 1..3 current
        public float SectorTime;
        public readonly float[] LastSector = { -1f, -1f, -1f };
        public readonly float[] BestSector = { -1f, -1f, -1f };
        public float SectorFlash; public int SectorFlashIdx = -1;
        public readonly List<float> LapTimes = new List<float>();
        public float PlayerFinishTime = -1f;         // official (incl. penalty)
        public bool WrongWay;
        public float OffTrackTimer, CrashTimer, CrashLean, GoTimer;
        public int CrashCount, RespawnCount;
        public string Message = ""; public float MessageTimer;
        public int ContactCount; public float LastImpactKmh, MaxImpactKmh;
        public string LastContact = "";
        public const float CountdownDuration = 3.1f;
        public const float RespawnPenalty = 3f;
        readonly float[,] _pairCool = new float[16, 16];
        int _trackIdx; float _along, _acc;
        State _prePause = State.Racing;
        float _sectorStart, _crashHeading, _crashLeanSign = 1f, _respawnGrace;
        readonly float[] _rivalLapStart = new float[16];
        readonly int[] _rivalLap = new int[16];
        readonly List<RivalAI.Traffic> _traffic = new List<RivalAI.Traffic>(12);
        public const float SimStep = 1f / 120f;

        public int ActiveRivals { get { return RaceMode == Mode.TimeTrial || Qualifying ? 0 : Rivals.Length; } }
        public int GridSize { get { return ActiveRivals + 1; } }
        public float OfficialTime { get { return RaceTime + PenaltyTotal; } }
        public float PlayerProgress { get { return PlayerDist - PlayerStartDist; } }
        /// Countdown lights lit (0..5); all out + GO at zero.
        public int LightsLit
        {
            get
            {
                if (RaceState != State.Countdown) return 0;
                float e = CountdownDuration - Countdown;
                if (e < 0.3f) return 0;
                return Mathf.Min(5, 1 + (int)((e - 0.3f) / 0.55f));
            }
        }

        public void PlacePlayerAtDist(float dist, float lat = 0f)
        {
            float x, y, z, heading;
            Track.Sample(dist, lat, out x, out y, out z, out heading);
            Player.X = x; Player.Y = y; Player.Z = z; Player.Heading = heading;
            _along = ((dist % Track.LapLength) + Track.LapLength) % Track.LapLength;
            _trackIdx = (int)(_along / Track.Step) % Mathf.Max(Track.Points.Count, 1);
            Player.Lat = lat;
        }

        void ResetPlayer()
        {
            Player.SpeedKmh = 0f; Player.Gear = 1; Player.Lean = 0f; Player.LeanVel = 0f;
            Player.Crashed = false; Player.Slide = 0f; Player.SlideTimer = 0f;
            Player.ThrottleIn = 0f; Player.BrakeIn = 0f; Player.Wheelie = 0f;
            Player.Stoppie = 0f; Player.Shake = 0f; Player.OffTrack = false;
            Player.TireTempF = 85f; Player.TireTempR = 85f;
            Player.TireWearF = 0f; Player.TireWearR = 0f; Player.Dist = 0f;
        }
        public static void SlotPos(int slot, out float dist, out float lat)
        {
            int row = (Mathf.Clamp(slot, 1, 11) - 1) / 2;
            dist = 36f - 9f * row;
            lat = slot % 2 == 1 ? -2.4f : 2.4f;
        }
        void ResetGrid()
        {
            Rivals = RivalAI.CreateGrid();
            Difficulty.Apply(Rivals); // Stage D (PRO = identity)
            float wetPace = 0.88f + 0.12f * EnvConfig.Grip; // AI slower in rain too
            int slot = 1;
            for (int i = 0; i < Rivals.Length; i++)
            {
                if (slot == GridSlot) slot++;
                float d, l; SlotPos(slot, out d, out l); slot++;
                Rivals[i].Dist = Rivals[i].StartDist = d;
                Rivals[i].Lat = l;
                Rivals[i].Skill *= wetPace;
                Rivals[i].FinishDist = Rivals[i].StartDist + TotalLaps * Track.LapLength;
                _rivalLapStart[i] = 0f; _rivalLap[i] = 1;
            }
            System.Array.Clear(_pairCool, 0, _pairCool.Length);
        }
        /// Menu backdrop: full grid placed, nobody moves.
        public void SetupGridPreview()
        {
            TotalLaps = RaceMode == Mode.Race ? 5 : 3;
            GridSlot = 9; PlayerStartDist = 0f;
            ResetPlayer(); ResetGrid();
            PlayerDist = 0f; Lap = 1; LapTime = 0f; RaceTime = 0f;
            PlacePlayerAtDist(0f, -2.4f);
            RaceState = State.Menu;
        }
        public void StartRace(Mode mode)
        {
            RaceMode = mode;
            TotalLaps = CustomLaps > 0 ? CustomLaps
                : mode == Mode.Race ? 5 : mode == Mode.Practice ? 999
                : mode == Mode.Sprint ? SprintConfig.Laps : 3;
            Player.WeatherGrip = EnvConfig.Grip; // Stage D weather grip
            Lap = 1; LapTime = 0f; LastLap = -1f; BestLap = -1f;
            RaceTime = 0f; PlayerDist = 0f; PenaltyTotal = 0f;
            Sector = 1; SectorTime = 0f; _sectorStart = 0f; SectorFlash = 0f;
            for (int i = 0; i < 3; i++) { LastSector[i] = -1f; BestSector[i] = -1f; }
            LapTimes.Clear(); PlayerFinishTime = -1f;
            WrongWay = false; OffTrackTimer = 0f; CrashTimer = 0f; CrashLean = 0f;
            CrashCount = 0; RespawnCount = 0; ContactCount = 0; MaxImpactKmh = 0f;
            Message = ""; MessageTimer = 0f; GoTimer = 0f; _respawnGrace = 0f;
            ResetPlayer(); ResetGrid();
            float slotDist, slotLat; SlotPos(GridSlot, out slotDist, out slotLat);
            PlayerStartDist = slotDist; PlayerDist = slotDist;
            PlacePlayerAtDist(slotDist, slotLat);
            ReplayStore.Clear(); ReplayStore.TrackId = TrackId; _replayAcc = 1f;
            _ghostLapSamples.Clear(); _ghostAcc = 0f;
            Countdown = CountdownDuration; RaceState = State.Countdown;
            Debug.Log("[ApexLean] StartRace mode=" + mode + " laps=" + TotalLaps
                + " rivals=" + ActiveRivals + " grid=" + GridSize
                + " slot=P" + GridSlot + " quali=" + Qualifying
                + " champRound=" + ChampRound + " env=" + EnvConfig.Label
                + " grip=" + EnvConfig.Grip.ToString("0.00")
                + " difficulty=" + Difficulty.Names[Difficulty.Idx]);
        }
        public void StartRace() { StartRace(RaceMode); }
        public void QuitToMenu() { SetupGridPreview(); Debug.Log("[ApexLean] quit to menu"); }
        public void SetPaused(bool paused)
        {
            if (paused && (RaceState == State.Racing || RaceState == State.Countdown))
            { _prePause = RaceState; RaceState = State.Paused; }
            else if (!paused && RaceState == State.Paused) RaceState = _prePause;
            Debug.Log("[ApexLean] paused=" + (RaceState == State.Paused));
        }
        public bool Paused { get { return RaceState == State.Paused; } }
        void ShowMessage(string m, float t = 2.6f) { Message = m; MessageTimer = t; }

        public int StepsLastFrame; public float DroppedTime; // Stage E pacing stats
        public void Tick(float dt, bool throttle, bool brake, float steer)
        {
            if (RaceState == State.Menu || RaceState == State.Paused) return;
            // Fixed 120 Hz sim, frame-pacing guard: at most 8 steps
            // (66 ms of sim) per render frame; excess backlog is
            // dropped (slow-motion under extreme hitch) instead of a
            // spiral of death. Normal 60/30 fps = 2/4 steps, untouched.
            _acc += Mathf.Min(dt, 0.25f);
            int steps = 0;
            while (_acc >= SimStep && steps < 8)
            { StepSim(SimStep, throttle, brake, steer); _acc -= SimStep; steps++; }
            if (_acc >= SimStep) { DroppedTime += _acc; _acc = 0f; }
            StepsLastFrame = steps;
        }

        void StepSim(float dt, bool throttle, bool brake, float steer)
        {
            if (MessageTimer > 0f) MessageTimer -= dt;
            if (SectorFlash > 0f) SectorFlash -= dt;
            if (GoTimer > 0f) GoTimer -= dt;
            if (RaceState == State.Countdown)
            {
                Countdown -= dt;
                // revving on the grid is allowed, bike does not move
                Player.ThrottleIn += ((throttle ? 1f : 0f) - Player.ThrottleIn) * dt * 6f;
                Player.Rpm = 0.18f + Player.ThrottleIn * 0.72f;
                if (Countdown <= 0f)
                {
                    RaceState = State.Racing; GoTimer = 1.1f;
                    ShowMessage("GO!", 1.1f);
                    Debug.Log("[ApexLean] GO mode=" + RaceMode);
                }
                return;
            }
            if (RaceState == State.Finished)
            {
                // cool-down: player coasts, rivals keep circulating
                Player.SpeedKmh = Mathf.Max(Player.SpeedKmh - 26f * dt, 0f);
                Player.X += Mathf.Sin(Player.Heading) * Player.SpeedKmh / 3.6f * dt;
                Player.Z += Mathf.Cos(Player.Heading) * Player.SpeedKmh / 3.6f * dt;
                StepRivals(dt);
                return;
            }
            if (RaceState != State.Racing) return;
            RaceTime += dt; LapTime += dt; SectorTime = RaceTime - _sectorStart;
            // Stage D replay recording at 10 Hz (player + rivals)
            _replayAcc += dt;
            if (_replayAcc >= 0.1f)
            {
                _replayAcc = 0f;
                ReplayStore.Record(RaceTime, Player, Rivals, ActiveRivals, PlayerDist);
            }
            if (RaceMode == Mode.TimeTrial)
            {
                _ghostAcc += dt;
                if (_ghostAcc >= 0.1f)
                {
                    _ghostAcc = 0f;
                    _ghostLapSamples.Add(new ReplayStore.GhostSample
                    {
                        Dist = PlayerDist - PlayerStartDist - (Lap - 1) * Track.LapLength,
                        X = Player.X, Y = Player.Y, Z = Player.Z,
                        Heading = Player.Heading, Lean = Player.Lean
                    });
                }
            }
            if (_respawnGrace > 0f) _respawnGrace -= dt;
            Player.Steer = steer;
            if (Player.Crashed)
            {
                // fall + slide: bike goes down to ~81 deg, slides along
                // crash heading with friction, slight yaw spin, then stop.
                CrashTimer -= dt;
                CrashLean += (_crashLeanSign * 1.42f - CrashLean) * Mathf.Min(1f, dt * 7f);
                Player.Heading += _crashLeanSign * 0.55f * dt
                    * Mathf.Clamp01(Player.SpeedKmh / 90f);
                Player.SpeedKmh = Mathf.Max(Player.SpeedKmh - 62f * dt, 0f);
                float v = Player.SpeedKmh / 3.6f;
                Player.X += Mathf.Sin(_crashHeading) * v * dt;
                Player.Z += Mathf.Cos(_crashHeading) * v * dt;
                var cn = Track.FindNearest(Player.X, Player.Z, _trackIdx);
                _trackIdx = cn.Index; Player.Lat = cn.Lat; Player.Y = cn.Y;
                float dA = WrapDelta(cn.Along - _along);
                if (Mathf.Abs(dA) < 5f) PlayerDist += dA;
                _along = cn.Along;
                if (CrashTimer <= 0f) Respawn(false);
            }
            else
            {
                Player.Step(dt, throttle, brake);
                if (Player.Crashed) BeginCrash();
                var near = Track.FindNearest(Player.X, Player.Z, _trackIdx);
                _trackIdx = near.Index; Player.Lat = near.Lat;
                Player.Y += (near.Y - Player.Y) * Mathf.Min(1f, dt * 3.5f);
                Player.OffTrack = Mathf.Abs(Player.Lat) > 9.2f; // gravel beyond runoff ribbon
                OffTrackTimer = Player.OffTrack ? OffTrackTimer + dt : 0f;
                // soft barrier at the fence line: scrub + push back in
                if (Mathf.Abs(Player.Lat) > 15f)
                {
                    float rx = Mathf.Cos(near.Heading), rz = -Mathf.Sin(near.Heading);
                    float excess = Mathf.Abs(Player.Lat) - 15f;
                    Player.X -= rx * Mathf.Sign(Player.Lat) * excess;
                    Player.Z -= rz * Mathf.Sign(Player.Lat) * excess;
                    Player.Lat = Mathf.Sign(Player.Lat) * 15f;
                    Player.SpeedKmh = Mathf.Max(Player.SpeedKmh - 140f * dt,
                        Mathf.Min(Player.SpeedKmh, 40f)); // fence scrub, not a full stop
                    Player.Shake = Mathf.Max(Player.Shake, 0.7f);
                }
                float dh = Mathf.DeltaAngle(Player.Heading * Mathf.Rad2Deg,
                                             near.Heading * Mathf.Rad2Deg);
                WrongWay = Mathf.Abs(dh) > 120f && Player.SpeedKmh > 15f;
                float dAlong = WrapDelta(near.Along - _along);
                if (Mathf.Abs(dAlong) < 5f) PlayerDist += dAlong;
                _along = near.Along;
                UpdateSectorsAndLap();
            }
            StepRivals(dt);
            SolveBikeCollisions(dt);
        }
        float WrapDelta(float d)
        {
            if (d > Track.LapLength / 2f) d -= Track.LapLength;
            if (d < -Track.LapLength / 2f) d += Track.LapLength;
            return d;
        }
        void RecordSector(int idx)
        {
            float t = RaceTime - _sectorStart;
            if (t > 1f)
            {
                LastSector[idx] = t;
                if (BestSector[idx] < 0f || t < BestSector[idx]) BestSector[idx] = t;
                SectorFlash = 2.4f; SectorFlashIdx = idx;
            }
            _sectorStart = RaceTime; SectorTime = 0f;
        }
        void UpdateSectorsAndLap()
        {
            float inLap = PlayerDist - PlayerStartDist - (Lap - 1) * Track.LapLength;
            int sec = Mathf.Clamp((int)(inLap / (Track.LapLength / 3f)) + 1, 1, 3);
            if (sec != Sector && inLap > 0f && inLap < Track.LapLength)
            { RecordSector(Sector - 1); Sector = sec; }
            if (PlayerDist >= PlayerStartDist + Track.LapLength * Lap)
            {
                RecordSector(2);
                LastLap = LapTime; LapTimes.Add(LapTime);
                bool newBest = BestLap < 0f || LapTime < BestLap;
                if (newBest) BestLap = LapTime;
                if (RaceMode == Mode.TimeTrial && newBest && _ghostLapSamples.Count > 20)
                    ReplayStore.SaveGhost(TrackId, _ghostLapSamples, LapTime);
                _ghostLapSamples.Clear();
                if (RecordProgress) ProgressStore.RecordLap(TrackId, (int)RaceMode, LapTime);
                Debug.Log("[ApexLean] LAP " + Lap + " time=" + LapTime.ToString("0.000")
                    + " best=" + BestLap.ToString("0.000") + " pos=P" + PlayerPosition());
                Lap++; LapTime = 0f; Sector = 1; _sectorStart = RaceTime;
                if (RaceMode != Mode.Practice && Lap > TotalLaps)
                {
                    RaceState = State.Finished;
                    PlayerFinishTime = OfficialTime;
                    if (Qualifying)
                    {
                        LastQualiSlot = QualiStore.GridSlotFor(BestLap, TrackId);
                        if (RecordProgress) QualiStore.Save(LastQualiSlot, TrackId, BestLap);
                    }
                    if (RecordProgress)
                        ProgressStore.RecordRace(TrackId, (int)RaceMode,
                            PlayerPosition(), BestLap);
                    ShowMessage("FINISH P" + PlayerPosition(), 4f);
                    Debug.Log("[ApexLean] FINISH pos=P" + PlayerPosition()
                        + " time=" + PlayerFinishTime.ToString("0.000")
                        + " bestLap=" + BestLap.ToString("0.000")
                        + " crashes=" + CrashCount + " penalty=" + PenaltyTotal);
                }
                else if (Lap == TotalLaps) ShowMessage("FINAL LAP!", 2.6f);
                else ShowMessage("LAP " + Lap + "/" + TotalLaps, 2.2f);
            }
        }
        void StepRivals(float dt)
        {
            _traffic.Clear();
            for (int i = 0; i < ActiveRivals; i++)
                _traffic.Add(new RivalAI.Traffic { Dist = Rivals[i].Dist, Lat = Rivals[i].Lat, SpeedKmh = Rivals[i].SpeedKmh });
            _traffic.Add(new RivalAI.Traffic { Dist = PlayerDist, Lat = Player.Lat, SpeedKmh = Player.SpeedKmh });
            for (int i = 0; i < ActiveRivals; i++)
            {
                RivalAI r = Rivals[i];
                // subtle rubber-band: +-1.5% pace by gap to player only
                float gap = r.Progress - PlayerProgress;
                r.Rubber = gap > 260f ? 0.985f : gap < -260f ? 1.015f : 1f;
                r.Step(dt, Track, _traffic);
                if (RaceState == State.Racing && !r.Finished
                    && RaceMode != Mode.Practice && r.Dist >= r.FinishDist)
                {
                    r.Finished = true; r.FinishTime = RaceTime;
                    Debug.Log("[ApexLean] rival finish " + r.Code + " t=" + RaceTime.ToString("0.0"));
                }
                float lapBoundary = r.StartDist + _rivalLap[i] * Track.LapLength;
                if (r.Dist >= lapBoundary && RaceTime > _rivalLapStart[i] + 20f)
                {
                    float lt = RaceTime - _rivalLapStart[i];
                    if (r.BestLap < 0f || lt < r.BestLap) r.BestLap = lt;
                    _rivalLapStart[i] = RaceTime; _rivalLap[i]++;
                }
            }
        }
        public void BeginCrash()
        {
            if (CrashTimer > 0f) return;
            CrashCount++;
            CrashTimer = 2.8f;
            _crashHeading = Player.Heading;
            _crashLeanSign = Player.Lean != 0f ? Mathf.Sign(Player.Lean) : 1f;
            CrashLean = Player.Lean;
            ShowMessage("CRASH!", 2.8f);
            Debug.Log("[ApexLean] CRASH #" + CrashCount + " kmh=" + Player.SpeedKmh.ToString("0")
                + " dist=" + PlayerDist.ToString("0"));
        }
        /// Respawn on the racing surface facing track direction,
        /// rolling start, +3 s official penalty, 2 s grace.
        public void Respawn(bool manual)
        {
            if (RaceState != State.Racing) return;
            PenaltyTotal += RespawnPenalty; LapTime += RespawnPenalty;
            RespawnCount++;
            Player.Crashed = false; CrashTimer = 0f; CrashLean = 0f;
            Player.Lean = 0f; Player.LeanVel = 0f; Player.Slide = 0f;
            Player.SpeedKmh = 30f; Player.Gear = 1; Player.Shake = 0f;
            PlacePlayerAtDist(PlayerDist, Mathf.Clamp(Player.Lat, -3f, 3f));
            WrongWay = false; OffTrackTimer = 0f; _respawnGrace = 2f;
            ShowMessage((manual ? "RESET" : "RESPAWN") + "  +" + RespawnPenalty.ToString("0") + "s PENALTY", 2.6f);
            Debug.Log("[ApexLean] RESPAWN manual=" + manual + " penaltyTotal=" + PenaltyTotal
                + " dist=" + PlayerDist.ToString("0"));
        }
        public int PlayerPosition()
        {
            int pos = 1;
            for (int i = 0; i < ActiveRivals; i++)
            {
                float d = Rivals[i].Progress - PlayerProgress;
                // grid tie-break: rows ahead of the player slot rank ahead
                if (d > 0.01f || (Mathf.Abs(d) <= 0.01f && Rivals[i].StartDist > PlayerStartDist)) pos++;
            }
            return pos;
        }
        public struct ResultRow
        {
            public string Code, Name; public bool IsPlayer, Finished;
            public float FinishTime, Progress, BestLap;
        }
        public List<ResultRow> BuildResults()
        {
            var rows = new List<ResultRow>();
            rows.Add(new ResultRow { Code = "YOU", Name = "King Yarrr " + GarageConfig.Number, IsPlayer = true,
                Finished = PlayerFinishTime > 0f, FinishTime = PlayerFinishTime,
                Progress = PlayerProgress, BestLap = BestLap });
            for (int i = 0; i < ActiveRivals; i++)
            {
                RivalAI r = Rivals[i];
                rows.Add(new ResultRow { Code = r.Code, Name = r.Name, IsPlayer = false,
                    Finished = r.Finished, FinishTime = r.FinishTime,
                    Progress = r.Progress, BestLap = r.BestLap });
            }
            rows.Sort((a, b) =>
            {
                if (a.Finished && b.Finished) return a.FinishTime.CompareTo(b.FinishTime);
                if (a.Finished) return -1;
                if (b.Finished) return 1;
                return b.Progress.CompareTo(a.Progress);
            });
            return rows;
        }
        /// QA: force a plausible finished race for results capture.
        public void QaForceResults()
        {
            GridSlot = 9; Qualifying = false; ChampRound = -1; CustomLaps = 0;
            StartRace(Mode.Quick);
            RaceState = State.Finished; Countdown = 0f;
            RaceTime = 342.6f; PenaltyTotal = 3f; PlayerFinishTime = OfficialTime;
            PlayerDist = TotalLaps * Track.LapLength;
            Lap = TotalLaps + 1; BestLap = 108.42f; LastLap = 110.18f;
            LapTimes.Clear(); LapTimes.Add(112.3f); LapTimes.Add(108.42f); LapTimes.Add(110.18f);
            CrashCount = 1;
            float[] ft = { 331.2f, 336.8f, 339.5f, -1f, -1f, 344.9f, -1f, -1f, -1f, -1f };
            for (int i = 0; i < Rivals.Length; i++)
            {
                RivalAI r = Rivals[i];
                r.BestLap = 106f + i * 1.7f;
                if (ft[i] > 0f)
                { r.Finished = true; r.FinishTime = ft[i]; r.Dist = r.FinishDist + 60f; }
                else r.Dist = r.StartDist + TotalLaps * Track.LapLength - (140f + i * 95f);
                r.SpeedKmh = 120f;
            }
            PlacePlayerAtDist(PlayerDist, 0f);
            Player.SpeedKmh = 90f;
            Debug.Log("[ApexLean] QA results pos=P" + PlayerPosition());
        }
        public string QaState()
        {
            return "state=" + RaceState + " track=" + ProgressStore.TrackNames[Mathf.Clamp(TrackId,0,2)] + " mode=" + RaceMode + " pos=P" + PlayerPosition()
                + "/" + GridSize + " lap=" + Lap + "/" + TotalLaps
                + " sector=S" + Sector + " raceT=" + RaceTime.ToString("0.0")
                + " lapT=" + LapTime.ToString("0.0")
                + " best=" + (BestLap > 0 ? BestLap.ToString("0.0") : "-")
                + " lights=" + LightsLit + " wrongWay=" + WrongWay
                + " offT=" + OffTrackTimer.ToString("0.0")
                + " crashes=" + CrashCount + " respawns=" + RespawnCount
                + " penalty=" + PenaltyTotal.ToString("0");
        }

        // ---- Bike-vs-bike collision (player<->rival, rival<->rival).
        // Each bike = capsule of 2 circles (front/rear, r=0.42 m) at
        // 120 Hz: max closing step ~0.2 m < diameter, no tunneling.
        // Response: positional separation (no pass-through), speed
        // exchange + friction scrub, lean disturbance; hard impact
        // while leaned = highside crash for player, wobble+shove for AI.
        struct Body { public float X, Z, Heading, SpeedKmh; public int Idx; }
        void SolveBikeCollisions(float dt)
        {
            var bodies = new Body[1 + ActiveRivals];
            bodies[0] = new Body { X = Player.X, Z = Player.Z, Heading = Player.Heading,
                SpeedKmh = Player.SpeedKmh, Idx = -1 };
            for (int i = 0; i < ActiveRivals; i++)
            {
                float x, y, z, h;
                Track.Sample(Rivals[i].Dist, Rivals[i].Lat, out x, out y, out z, out h);
                bodies[i + 1] = new Body { X = x, Z = z, Heading = h,
                    SpeedKmh = Rivals[i].SpeedKmh, Idx = i };
            }
            for (int i = 0; i < bodies.Length; i++)
                for (int j = i + 1; j < bodies.Length; j++)
                {
                    if (_pairCool[i, j] > 0f) _pairCool[i, j] -= dt;
                    CollidePair(ref bodies[i], ref bodies[j], i, j);
                }
        }
        void CollidePair(ref Body a, ref Body b, int ia, int ib)
        {
            const float R = 0.42f, Half = 0.78f;
            float bestPen = 0f, bnx = 0f, bnz = 0f;
            for (int ca = -1; ca <= 1; ca += 2)
                for (int cb = -1; cb <= 1; cb += 2)
                {
                    float ax = a.X + Mathf.Sin(a.Heading) * Half * ca;
                    float az = a.Z + Mathf.Cos(a.Heading) * Half * ca;
                    float bx = b.X + Mathf.Sin(b.Heading) * Half * cb;
                    float bz = b.Z + Mathf.Cos(b.Heading) * Half * cb;
                    float dx = bx - ax, dz = bz - az;
                    float d2 = dx * dx + dz * dz, rr = R * 2f;
                    if (d2 >= rr * rr || d2 < 1e-6f) continue;
                    float d = Mathf.Sqrt(d2), pen = rr - d;
                    if (pen > bestPen) { bestPen = pen; bnx = dx / d; bnz = dz / d; }
                }
            if (bestPen <= 0f) return;
            // velocities along headings (m/s)
            float avx = Mathf.Sin(a.Heading) * a.SpeedKmh / 3.6f;
            float avz = Mathf.Cos(a.Heading) * a.SpeedKmh / 3.6f;
            float bvx = Mathf.Sin(b.Heading) * b.SpeedKmh / 3.6f;
            float bvz = Mathf.Cos(b.Heading) * b.SpeedKmh / 3.6f;
            float closing = -((bvx - avx) * bnx + (bvz - avz) * bnz); // >0 approaching
            // positional separation: half each, no pass-through
            PushBody(ref a, -bnx * bestPen * 0.55f, -bnz * bestPen * 0.55f);
            PushBody(ref b,  bnx * bestPen * 0.55f,  bnz * bestPen * 0.55f);
            if (_pairCool[ia, ib] > 0f) return; // sustained rub: separate only
            _pairCool[ia, ib] = 0.35f;
            float impactKmh = Mathf.Max(closing, 0f) * 3.6f;
            bool aApproaches = ((avx - bvx) * bnx + (avz - bvz) * bnz) > 0f;
            ApplyHit(ref a, bnx, bnz, impactKmh, aApproaches);
            ApplyHit(ref b, -bnx, -bnz, impactKmh, !aApproaches);
            ContactCount++;
            LastImpactKmh = impactKmh;
            if (impactKmh > MaxImpactKmh) MaxImpactKmh = impactKmh;
            LastContact = (a.Idx < 0 ? "PLAYER" : Rivals[a.Idx].Code) + " x "
                        + (b.Idx < 0 ? "PLAYER" : Rivals[b.Idx].Code);
            Debug.Log("[ApexLean] CONTACT " + LastContact + " impact=" + impactKmh.ToString("0")
                + "kmh pen=" + bestPen.ToString("0.00") + "m count=" + ContactCount);
        }
        void PushBody(ref Body body, float dx, float dz)
        {
            body.X += dx; body.Z += dz;
            if (body.Idx < 0) { Player.X += dx; Player.Z += dz; return; }
            var r = Rivals[body.Idx];
            float fx = Mathf.Sin(body.Heading), fz = Mathf.Cos(body.Heading);
            r.Dist += dx * fx + dz * fz;              // along-track component
            r.Lat += dx * fz - dz * fx;               // right = (cos h, -sin h)
            r.Lat = Mathf.Clamp(r.Lat, -8.5f, 8.5f);
        }
        void ApplyHit(ref Body body, float nx, float nz, float impactKmh, bool approacher)
        {
            if (body.Idx < 0)
            {
                // momentum: approacher sheds closing speed, struck bike is pushed
                Player.SpeedKmh = Mathf.Max(Player.SpeedKmh
                    + (approacher ? -(impactKmh * 0.72f + 3f) : impactKmh * 0.30f - 2f), 0f);
                // lean disturbance away from hit side
                float rightX = Mathf.Cos(Player.Heading), rightZ = -Mathf.Sin(Player.Heading);
                float side = nx * rightX + nz * rightZ;
                Player.LeanVel += side * (0.35f + impactKmh * 0.02f);
                Player.Slide = Mathf.Min(Player.Slide + impactKmh * 0.012f, 1f);
                // hard hit, or any solid hit while deeply leaned: highside
                bool hard = impactKmh > 34f;
                bool leanedHit = impactKmh > 22f && Mathf.Abs(Player.Lean) > 0.80f;
                if ((hard || leanedHit) && !Player.Crashed && _respawnGrace <= 0f)
                {
                    Player.Crashed = true; BeginCrash();
                    Debug.Log("[ApexLean] CONTACT CRASH impact=" + impactKmh.ToString("0")
                        + "kmh lean=" + Player.Lean.ToString("0.00"));
                }
            }
            else
            {
                var r = Rivals[body.Idx];
                r.SpeedKmh = Mathf.Max(r.SpeedKmh
                    + (approacher ? -(impactKmh * 0.78f + 3f) : impactKmh * 0.32f - 2f), 0f);
                if (impactKmh > 12f) r.Wobble = Mathf.Min(0.6f + impactKmh * 0.03f, 2.2f);
            }
        }

        /// Deterministic collision proof on a synthetic straight:
        /// (1) rear-end 180 vs 90, (2) leaned side-swipe, (3) hard
        /// rear-end 240 vs 60 (crash), (4) rival-vs-rival. Returns
        /// measured numbers; used by Editor batchmode test.
        public string CollisionSelfTest()
        {
            var sb = new System.Text.StringBuilder();
            Track = new TrackCenterline { Step = 8f };
            for (int i = 0; i < 200; i++) Track.Points.Add(new[] { 0f, 0f, i * 8f });
            System.Func<string> run = () =>
            {
                float minGap = float.MaxValue; int contacts0 = ContactCount;
                for (int step = 0; step < 240; step++)
                {
                    Player.Z += Player.SpeedKmh / 3.6f * SimStep;
                    Player.X += Mathf.Sin(Player.Heading) * Player.SpeedKmh / 3.6f * SimStep;
                    foreach (var r in Rivals) if (r.SpeedKmh > 0f) r.Dist += r.SpeedKmh / 3.6f * SimStep;
                    SolveBikeCollisions(SimStep);
                    float rx, ry, rz, rh;
                    Track.Sample(Rivals[0].Dist, Rivals[0].Lat, out rx, out ry, out rz, out rh);
                    float gap = Mathf.Sqrt((Player.X - rx) * (Player.X - rx) + (Player.Z - rz) * (Player.Z - rz));
                    if (gap < minGap) minGap = gap;
                }
                return "contacts=" + (ContactCount - contacts0) + " minCenterGap=" + minGap.ToString("0.00")
                    + "m playerKmh=" + Player.SpeedKmh.ToString("0") + " rivalKmh=" + Rivals[0].SpeedKmh.ToString("0")
                    + " crashed=" + Player.Crashed + " maxImpact=" + MaxImpactKmh.ToString("0") + "kmh";
            };
            System.Action<float, float, float, float, float> setup = (pKmh, rKmh, rDist, rLat, lean) =>
            {
                Rivals = RivalAI.CreateGrid();
                for (int i = 1; i < Rivals.Length; i++) { Rivals[i].Dist = 900f + i * 50f; Rivals[i].SpeedKmh = 0f; }
                Player.X = 0f; Player.Z = 100f; Player.Heading = 0f; Player.SpeedKmh = pKmh;
                Player.Lean = lean; Player.LeanVel = 0f; Player.Crashed = false; Player.Slide = 0f;
                Rivals[0].Dist = 100f + rDist; Rivals[0].Lat = rLat; Rivals[0].SpeedKmh = rKmh; Rivals[0].Wobble = 0f;
                MaxImpactKmh = 0f;
                System.Array.Clear(_pairCool, 0, _pairCool.Length);
            };
            setup(180f, 90f, 14f, 0f, 0f); sb.AppendLine("rear-end 180v90: " + run());
            setup(150f, 150f, 0.5f, 1.15f, 0.9f); Player.Heading = 0.16f; // angled into rival, deep lean
            sb.AppendLine("leaned side-swipe 150: " + run());
            setup(240f, 60f, 16f, 0f, 0f); sb.AppendLine("hard rear-end 240v60: " + run());
            // rival vs rival: player parked far away, BLU faster behind YEL
            setup(0f, 200f, 300f, 0f, 0f); Player.Z = 0f;
            Rivals[1].Dist = Rivals[0].Dist + 12f; Rivals[1].Lat = 0f; Rivals[1].SpeedKmh = 100f;
            int c0 = ContactCount;
            for (int step = 0; step < 240; step++)
            {
                foreach (var r in Rivals) if (r.SpeedKmh > 0f) r.Dist += r.SpeedKmh / 3.6f * SimStep;
                SolveBikeCollisions(SimStep);
            }
            sb.AppendLine("rival-vs-rival 200v100: contacts=" + (ContactCount - c0)
                + " BLU=" + Rivals[0].SpeedKmh.ToString("0") + "kmh YEL=" + Rivals[1].SpeedKmh.ToString("0")
                + "kmh wobbleBLU=" + Rivals[0].Wobble.ToString("0.0") + "s");
            return sb.ToString();
        }

    }
}