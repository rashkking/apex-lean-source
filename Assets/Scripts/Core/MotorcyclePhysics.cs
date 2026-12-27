using System;
namespace ApexLean.Core
{
    /// Heading-based connected motorcycle physics, ported from v4.1 physics().
    /// Pure C# (no UnityEngine) so it is unit-testable headless and the exact
    /// same numbers drive WebGL, iOS and tests. Sign convention: steer +1
    /// = right, lean + = right. UNITY frame (+Z fwd, +X right, left-handed):
    /// yaw rate is +tan(lean)*g/v. NOTE Three.js v4.1 used the negative
    /// sign in its right-handed frame; magnitudes identical, sign adapted
    /// so right steer turns right on screen (Codex review 2026-12-26).
    public sealed class MotorcyclePhysics
    {
        public float SpeedKmh, Lean, LeanVel, Heading, X, Z, Y;
        public float ThrottleIn, BrakeIn, Steer;            // inputs -1..1 / 0..1
        public int Gear = 1;
        public float Rpm = 0.18f, Slide, SlideTimer, Pitch, Wheelie;
        public float LoadF = 0.5f, SuspF, SuspR, AccelLong, Stoppie;
        public float TireTempF = 85f, TireTempR = 85f, TireWearF, TireWearR;
        public float GripUseF, GripUseR, TcsCut, Lat;
        public float GripF = 1f, GripR = 1f, FrontPush, Shake, KerbBump, Dist;
        public float SlipAngle, SuspFVel, SuspRVel, YawRate; // lanjut2 physical states
        public float EngineBrake, DragDecel;
        public bool OffTrack, Kerb, Sliding, TuckWarn, Crashed;
        public float WeatherGrip = 1f; // Stage D: 1 cerah, 0.92 mendung, 0.78 hujan
        float _tuckTimer, _shiftCool;
        public event Action Shifted;
        public BikeSetup Setup = new BikeSetup();

        static readonly float[] GearTop0 = { 0, 92, 122, 152, 190, 232, 285 };
        static readonly float[] GearFloor0 = { 0, 0, 48, 78, 108, 142, 178 };
        static float Clamp(float v, float a, float b) { return Math.Max(a, Math.Min(b, v)); }
        static float TireGrip(float temp, float wear)
        {
            // Cold rubber is greasy, overheated rubber goes off, worn
            // rubber loses real bite: temp/wear must be felt, not HUD-only.
            float t = temp < 60f ? 0.76f + temp / 60f * 0.20f
                    : temp <= 112f ? 0.96f + (temp - 60f) / 52f * 0.04f
                    : Math.Max(0.80f, 1f - (temp - 112f) * 0.006f);
            return t * (1f - Math.Min(wear, 1f) * 0.25f);
        }

        public void Step(float dt, bool throttle, bool brake)
        {
            if (Crashed) { SpeedKmh = Math.Max(SpeedKmh - 90f * dt, 0f); return; }
            Setup.ClampAll();
            ThrottleIn += ((throttle ? 1f : 0f) - ThrottleIn) * Math.Min(1f, dt * (throttle ? 5f : 9f));
            BrakeIn += ((brake ? 1f : 0f) - BrakeIn) * Math.Min(1f, dt * (brake ? 7f : 10f));
            float gearTop = GearTop0[Gear] * BikeSetup.GearingTop[Setup.Gearing];
            float gearFloor = GearFloor0[Gear] * BikeSetup.GearingTop[Setup.Gearing];
            float leanAbs = Math.Abs(Lean);
            float v = SpeedKmh / 3.6f;

            float absLat = Math.Abs(Lat);
            Kerb = absLat > 6.0f && absLat <= 7.3f;          // kerb ribbon 6.0-7.3
            bool runoff = absLat > 7.3f && absLat <= 9.2f;   // painted runoff
            float surface = OffTrack ? 0.42f : runoff ? 0.82f : Kerb ? 0.90f : 1.0f;
            float wg = Clamp(WeatherGrip, 0.5f, 1f);
            // Aero downforce (from user MotoGPPhysics snippet, adapted):
            // wing load grows with v^2, +10% grip at 280 km/h. Their
            // Rigidbody mass/torque/brake numbers and maxSpeed*3.6 bug
            // (km/h treated as m/s) are NOT adopted: heading physics
            // here is already calibrated/tested.
            float downforce = 1f + 0.10f * (SpeedKmh / 280f) * (SpeedKmh / 280f);
            float gripF = TireGrip(TireTempF, TireWearF) * surface * wg * downforce;
            float gripR = TireGrip(TireTempR, TireWearR) * surface * wg * downforce;
            GripF = gripF; GripR = gripR;

            // Weight transfer + suspension (fork dive / rear squat).
            // Braking loads the front tyre hard (user: "baikin fisika
            // ngerem"): up to ~72% front under full brake at speed.
            // Load transfer from actual longitudinal accel (prev step):
            // dLoad = a * h / (g * wheelbase), h~0.55 m, L~1.45 m.
            float aMs2 = AccelLong / 3.6f;
            float loadTarget = Clamp(0.52f - aMs2 * 0.038f, 0.30f, 0.74f);
            LoadF += (loadTarget - LoadF) * Math.Min(1f, dt * 6f);
            float loadR = 1f - LoadF;
            // Suspension spring-damper with velocity: fork dive overshoots
            // slightly then settles, rear squats on throttle (not a lerp).
            SuspFVel += (((LoadF - 0.5f) * 2.2f - SuspF) * 55f - SuspFVel * 11f) * dt;
            SuspF += SuspFVel * dt;
            SuspRVel += (((loadR - 0.5f) * 2.2f - SuspR) * 48f - SuspRVel * 10f) * dt;
            SuspR += SuspRVel * dt;

            float latDemand = Math.Min(1.30f, Math.Abs((float)Math.Tan(Lean)) * 0.85f * Math.Min(SpeedKmh / 110f, 1f)); // tan(lean)=lat g

            // Engine x power map x gearing; TCS cuts on rear-slip demand
            float cornerLoad = Math.Min(1.05f, leanAbs * (0.30f + SpeedKmh / 260f));
            float driveGrip = Math.Max(0.18f, 1f - cornerLoad * cornerLoad * 0.78f);
            float slideDemandRaw = ThrottleIn * Math.Max(0f, leanAbs - 0.72f) * (SpeedKmh > 60f ? 1.55f : 0.4f);
            float tcsAuth = BikeSetup.TcsAuthority[Setup.Tcs];
            TcsCut += (Math.Min(slideDemandRaw, 1f) * tcsAuth - TcsCut) * Math.Min(1f, dt * 8f);
            float accel = 0f;
            if (ThrottleIn > 0.01f)
            {
                float headroom = Math.Max(0f, 1f - SpeedKmh / gearTop);
                float torqueCurve = 0.78f + 0.22f * (float)Math.Sin(Math.Min(Rpm, 1f) * Math.PI * 0.62);
                accel += (38f - Gear * 2.6f) * (0.42f + 0.58f * headroom) * torqueCurve
                    * ThrottleIn * (1f - TcsCut) * BikeSetup.PwrMap[Setup.Pwr]
                    * BikeSetup.GearingAcc[Setup.Gearing]
                    * (0.45f + 0.55f * driveGrip) * (0.55f + loadR) * (0.72f + 0.28f * wg);
                if (Gear <= 2 && SpeedKmh < 140f) accel = Math.Min(accel, BikeSetup.AwCapKmh2[Setup.Aw]);
                // Wheelie from post-AW drive: AW0 lifts hard in low gears,
                // AW3 keeps the front down (and caps drive to do it).
                float awSuppress = 1f - Setup.Aw * 0.24f;
                float wheelieTarget = Math.Min(1f, Math.Max(0f, accel - 11f) / 13f)
                    * (Gear <= 2 ? 1f : Gear == 3 ? 0.45f : 0.15f) * awSuppress
                    * Clamp(1.15f - leanAbs, 0f, 1f);
                Wheelie += (wheelieTarget - Wheelie) * Math.Min(1f, dt * 3.5f);
            }
            else Wheelie += (0f - Wheelie) * Math.Min(1f, dt * 3f);

            // Front/rear brakes, each limited by its traction circle
            float brakeTotal = 68f * BrakeIn; // ~1.9 g peak, MotoGP carbon brakes
            float brakeFdem = brakeTotal * Setup.BrakeBalance;
            float brakeRdem = brakeTotal * (1f - Setup.BrakeBalance);
            float capF = 62f * (0.32f + LoadF) * gripF, capR = 62f * (0.32f + loadR) * gripR;
            float latF = latDemand * 58f * (0.4f + LoadF), latR = latDemand * 58f * (0.4f + loadR);
            GripUseF = (float)Math.Sqrt(brakeFdem * brakeFdem + latF * latF) / capF;
            float rearLong = brakeRdem + accel * 0.8f;
            GripUseR = (float)Math.Sqrt(rearLong * rearLong + latR * latR) / capR;
            // Braking force itself scales with available tyre grip:
            // cold/worn/gravel tyres genuinely stop longer.
            accel -= brakeFdem * Clamp(gripF, 0.45f, 1f) / Math.Max(1f, (float)Math.Sqrt(GripUseF));
            accel -= brakeRdem * Clamp(gripR, 0.45f, 1f) / Math.Max(1f, (float)Math.Sqrt(GripUseR));
            EngineBrake = ThrottleIn < 0.05f
                ? (8.5f - Gear) * Math.Min(1f, SpeedKmh / 90f) * BikeSetup.EbsMap[Setup.Ebs] * (0.5f + loadR) : 0f;
            accel -= EngineBrake;
            DragDecel = SpeedKmh * SpeedKmh * 0.000105f + SpeedKmh * 0.012f;
            accel -= DragDecel;
            if (OffTrack) accel -= 42f * Math.Min(1f, SpeedKmh / 120f) + ThrottleIn * 14f; // gravel drags hard
            float jerk = (accel - AccelLong) * Math.Min(1f, dt * 7f);
            AccelLong += Clamp(jerk, -260f * dt, 260f * dt); // jerk limit, no snap
            SpeedKmh = Clamp(SpeedKmh + accel * dt, 0f, 299f);

            _shiftCool = Math.Max(0f, _shiftCool - dt);
            if (Setup.AutoGear && _shiftCool <= 0f)
            {
                if (Rpm > 0.90f && Gear < 6 && throttle) { Gear++; _shiftCool = 0.35f; if (Shifted != null) Shifted(); }
                else if (SpeedKmh < gearFloor - 10f && Gear > 1) { Gear--; _shiftCool = 0.35f; }
            }
            else if (!Setup.AutoGear && SpeedKmh < gearFloor - 26f && Gear > 1 && !throttle) Gear--;
            // Recompute after any shift: using the old gear's floor/span
            // kept RPM >0.90 and double-shifted (playtest gear bug).
            gearTop = GearTop0[Gear] * BikeSetup.GearingTop[Setup.Gearing];
            gearFloor = GearFloor0[Gear] * BikeSetup.GearingTop[Setup.Gearing];
            float span = Math.Max(gearTop - gearFloor, 1f);
            Rpm = Clamp(0.18f + 0.82f * (SpeedKmh - gearFloor) / span + Slide * 0.22f, 0.12f, 1f);

            // Working range ~85-105C: gentle heating, real cooling.
            // (Playtest 2026-12-26: 100->126C red in 8 s was absurd.)
            // Equilibrium model: temp chases a workload target slowly,
            // so hard riding settles ~95-108C instead of exploding.
            float targetF = (80f + GripUseF * 20f + latDemand * 8f) * (0.82f + 0.18f * wg);
            float targetR = (80f + GripUseR * 20f + Slide * 22f) * (0.82f + 0.18f * wg);
            TireTempF = Clamp(TireTempF + (targetF - TireTempF) * Math.Min(1f, dt * 0.045f), 40f, 135f);
            TireTempR = Clamp(TireTempR + (targetR - TireTempR) * Math.Min(1f, dt * 0.045f), 40f, 135f);
            if (GripUseF > 0.75f) TireWearF = Math.Min(1f, TireWearF + dt * 0.0016f * GripUseF);
            if (GripUseR > 0.75f || Slide > 0.4f) TireWearR = Math.Min(1f, TireWearR + dt * 0.0018f * Math.Max(GripUseR, Slide));

            // Lean spring-damper: MotoGP-deep. Full steer reaches ~51 deg at
            // 85 km/h and 58-60 deg from ~110 km/h up (user feedback
            // 2026-12-26: old curve only showed ~32 deg in real corners).
            // Partial analog steer is shaped (pow 0.72) so a half-press
            // already leans properly; full press still = 1. Saturated
            // front under braking stands the bike up a little, never inverts.
            float maxLean = (0.54f + 0.58f * Math.Min(SpeedKmh / 100f, 1f)) * (0.86f + 0.14f * wg)
                * (1f - Math.Min(Math.Max(GripUseF - 0.95f, 0f), 0.30f) * 0.22f);
            float steerEff = Math.Sign(Steer) * (float)Math.Pow(Math.Abs(Steer), 0.85f);
            float stiffness = (98f - Math.Min(SpeedKmh / 300f, 1f) * 38f) * Setup.SteerSensitivity;
            LeanVel += ((steerEff * maxLean - Lean) * stiffness - LeanVel * 1.84f * (float)Math.Sqrt(stiffness)) * dt; // zeta~0.92
            Lean = Clamp(Lean + LeanVel * dt, -1.08f, 1.08f);

            float slideDemand = slideDemandRaw * (1f - tcsAuth * 0.75f) / Math.Max(gripR, 0.4f);
            Slide += (Math.Min(slideDemand, 1f) - Slide) * Math.Min(1f, dt * 3.2f);
            Sliding = Slide > 0.45f;
            SlideTimer = Slide > 0.82f ? SlideTimer + dt : Math.Max(0f, SlideTimer - dt * 2f);

            // Heading-based turning: lean truly yaws the bike (v3.2 sign).
            // Physical yaw: yaw = g*tan(lean)/v. Small low-speed assist
            // only (was 1.75x boost = corkscrew arcade feel).
            float boost = 1.28f - 0.16f * Math.Min(SpeedKmh / 280f, 1f);
            float yawRate = (float)Math.Tan(Lean) * 9.81f / Math.Max(v, 9f) * boost;
            yawRate = Clamp(yawRate, -0.95f, 0.95f);
            YawRate = yawRate;
            yawRate += Steer * 0.45f * (float)Math.Exp(-v / 12f) * Math.Min(v / 3f, 1f);
            if (OffTrack) yawRate *= 0.58f; // front plows in gravel, barely turns
            // Front tyre saturated -> bike pushes wide (understeer) before
            // any tuck: separate front-grip feel from rear slide.
            FrontPush = Clamp((GripUseF - 0.92f) * 2.2f, 0f, 1f) * Clamp(leanAbs / 0.6f, 0f, 1f);
            yawRate *= 1f - FrontPush * 0.38f;
            // Controlled rear slide helps rotate the bike into the corner.
            yawRate += Math.Sign(Lean) * Slide * 0.10f * Clamp(SpeedKmh / 120f, 0f, 1f);
            Heading += yawRate * dt;
            Dist += v * dt;
            // Surface feel: gravel shakes hard, kerb rumbles in bumps.
            KerbBump = Kerb ? (float)Math.Sin(Dist * 9.0f) * Clamp(SpeedKmh / 160f, 0f, 1f) : 0f;
            float shakeTarget = OffTrack ? 0.55f + 0.45f * Clamp(SpeedKmh / 180f, 0f, 1f)
                : Kerb ? 0.30f * Clamp(SpeedKmh / 160f, 0f, 1f)
                : FrontPush * 0.35f + Slide * 0.18f;
            Shake += (shakeTarget - Shake) * Math.Min(1f, dt * 6f);
            float slipTarget = Math.Sign(Lean) * Slide * 0.14f
                * Clamp(SpeedKmh / 140f, 0f, 1f);
            SlipAngle += (slipTarget - SlipAngle) * Math.Min(1f, dt * 4f);
            float velHeading = Heading - SlipAngle; // rear steps out, nose points in
            X += (float)Math.Sin(velHeading) * v * dt;
            Z += (float)Math.Cos(velHeading) * v * dt;

            TuckWarn = GripUseF > 0.85f && BrakeIn > 0.40f && leanAbs > 0.45f && SpeedKmh > 60f;
            _tuckTimer = (GripUseF > 1.02f && BrakeIn > 0.65f && leanAbs > 0.52f && SpeedKmh > 55f)
                ? _tuckTimer + dt : Math.Max(0f, _tuckTimer - dt * 2.5f);
            // Lowside only beyond the usable lean envelope (58-60 deg is
            // now normal MotoGP cornering, not a crash by itself).
            bool lowside = leanAbs > 1.08f && SpeedKmh > 120f && cornerLoad > 1.10f;
            if (lowside || SlideTimer > 1.6f || _tuckTimer > 0.35f) { Crashed = true; Sliding = false; }

            // Rear lift (stoppie) only under very hard braking at speed,
            // progressive and capped so it stays controllable.
            float stoppieTarget = Clamp((BrakeIn - 0.72f) * 2.2f, 0f, 1f)
                * Clamp((SpeedKmh - 70f) / 130f, 0f, 1f)
                * Clamp((LoadF - 0.60f) * 6f, 0f, 1f) * (leanAbs < 0.35f ? 1f : 0.25f);
            Stoppie += (stoppieTarget - Stoppie) * Math.Min(1f, dt * 4f);
            float targetPitch = SuspF * 0.075f - SuspR * 0.035f - Wheelie * 0.06f + Stoppie * 0.075f + KerbBump * 0.012f;
            Pitch += (targetPitch - Pitch) * Math.Min(1f, dt * 6f);
        }
    }
}
